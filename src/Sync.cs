// Sincronización en dos sentidos con un calendario de iCloud (CalDAV), para verlo en el iPhone.
// - PC -> iPhone: eventos propios (datos\eventos.json) y entregas del curso pendientes, con alertas.
// - iPhone -> PC: lo que se añade, cambia o borra en el calendario "Mi calendario" (también con Siri).
// Credenciales: Apple ID + contraseña específica de app en el Administrador de credenciales de
// Windows (cifradas por el sistema para este usuario). Nunca se escriben en logs ni en datos\.
// Estado (no secreto): datos\icloud.json. Solo se escribe cuando algo cambia (el disco D: es lento).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

namespace MiCalendario
{
    // --------------------------------------------- Administrador de credenciales
    static class Credencial
    {
        const string Destino = "MiCalendario/iCloud";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDENTIAL
        {
            public int Flags, Type;
            public string TargetName, Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist, AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias, UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredRead(string target, int type, int flags, out IntPtr cred);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredWrite(ref CREDENTIAL cred, int flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredDelete(string target, int type, int flags);
        [DllImport("advapi32.dll")]
        static extern void CredFree(IntPtr cred);

        public static bool Leer(out string usuario, out string clave)
        {
            usuario = clave = null;
            IntPtr p;
            if (!CredRead(Destino, 1, 0, out p)) return false;
            try
            {
                var c = (CREDENTIAL)Marshal.PtrToStructure(p, typeof(CREDENTIAL));
                usuario = c.UserName;
                clave = c.CredentialBlobSize > 0 ? Marshal.PtrToStringUni(c.CredentialBlob, c.CredentialBlobSize / 2) : "";
                return !string.IsNullOrEmpty(usuario) && !string.IsNullOrEmpty(clave);
            }
            finally { CredFree(p); }
        }

        public static bool Guardar(string usuario, string clave)
        {
            var bytes = Encoding.Unicode.GetBytes(clave);
            var blob = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                var c = new CREDENTIAL
                {
                    Type = 1 /*GENERIC*/, TargetName = Destino, UserName = usuario, Persist = 2 /*LOCAL_MACHINE*/,
                    CredentialBlob = blob, CredentialBlobSize = bytes.Length, Comment = "Mi calendario: sincronización con iCloud"
                };
                return CredWrite(ref c, 0);
            }
            finally { Array.Clear(bytes, 0, bytes.Length); Marshal.FreeHGlobal(blob); }
        }

        public static void Borrar() { CredDelete(Destino, 1, 0); }
    }

    // ------------------------------------------------------------- cliente CalDAV
    sealed class CalDav
    {
        public const string Nombre = "Mi calendario";
        const string Raiz = "https://caldav.icloud.com/";
        readonly string auth;

        public sealed class Remoto { public string Href, Etag, Ics; }
        public sealed class Respuesta { public int Codigo; public string Cuerpo, Etag, Url; }

        public CalDav(string usuario, string clave)
        {
            auth = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(usuario + ":" + clave));
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        }

        public Respuesta Pedir(string metodo, string url, string cuerpo, string tipo, string depth = null,
                               string ifMatch = null, string ifNoneMatch = null)
        {
            for (var saltos = 0; saltos < 5; saltos++)
            {
                var uri = new Uri(url);
                if (uri.Scheme != "https" || !uri.Host.EndsWith(".icloud.com", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Destino no permitido: " + uri.Host);
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.Method = metodo;
                req.AllowAutoRedirect = false;
                req.Timeout = req.ReadWriteTimeout = 30000;
                req.UserAgent = "MiCalendario/1.0";
                req.Headers["Authorization"] = auth;
                if (depth != null) req.Headers["Depth"] = depth;
                if (ifMatch != null) req.Headers["If-Match"] = ifMatch;
                if (ifNoneMatch != null) req.Headers["If-None-Match"] = ifNoneMatch;
                if (cuerpo != null)
                {
                    var b = Encoding.UTF8.GetBytes(cuerpo);
                    req.ContentType = tipo;
                    req.ContentLength = b.Length;
                    using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
                }
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException ex)
                {
                    resp = ex.Response as HttpWebResponse;
                    if (resp == null) throw;
                }
                using (resp)
                {
                    var codigo = (int)resp.StatusCode;
                    if (codigo >= 300 && codigo < 400 && resp.Headers["Location"] != null)
                    {
                        url = new Uri(uri, resp.Headers["Location"]).ToString();
                        continue;
                    }
                    string texto;
                    using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) texto = r.ReadToEnd();
                    return new Respuesta { Codigo = codigo, Cuerpo = texto, Etag = resp.Headers["ETag"], Url = url };
                }
            }
            throw new InvalidOperationException("Demasiadas redirecciones");
        }

        static XmlNamespaceManager Ns(XmlDocument d)
        {
            var ns = new XmlNamespaceManager(d.NameTable);
            ns.AddNamespace("d", "DAV:");
            ns.AddNamespace("c", "urn:ietf:params:xml:ns:caldav");
            return ns;
        }

        Respuesta Propfind(string url, string depth, string props)
        {
            var r = Pedir("PROPFIND", url, "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\" " +
                "xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop>" + props + "</d:prop></d:propfind>",
                "application/xml; charset=utf-8", depth);
            if (r.Codigo == 401) throw new UnauthorizedAccessException("Apple rechazó el usuario o la contraseña específica de app (401).");
            if (r.Codigo != 207) throw new InvalidOperationException("PROPFIND " + r.Codigo);
            return r;
        }

        // Busca (o crea) el calendario "Mi calendario" y devuelve su URL absoluta.
        public string BuscarOCrearCalendario(out bool creado)
        {
            creado = false;
            var r1 = Propfind(Raiz, "0", "<d:current-user-principal/>");
            var x1 = new XmlDocument(); x1.LoadXml(r1.Cuerpo);
            var principal = x1.SelectSingleNode("//d:current-user-principal/d:href", Ns(x1));
            if (principal == null) throw new InvalidOperationException("Sin principal");
            var urlPrincipal = new Uri(new Uri(r1.Url), principal.InnerText.Trim()).ToString();

            var r2 = Propfind(urlPrincipal, "0", "<c:calendar-home-set/>");
            var x2 = new XmlDocument(); x2.LoadXml(r2.Cuerpo);
            var home = x2.SelectSingleNode("//c:calendar-home-set/d:href", Ns(x2));
            if (home == null) throw new InvalidOperationException("Sin calendar-home-set");
            var urlHome = new Uri(new Uri(r2.Url), home.InnerText.Trim()).ToString();
            if (!urlHome.EndsWith("/")) urlHome += "/";

            var r3 = Propfind(urlHome, "1", "<d:displayname/><d:resourcetype/>");
            var x3 = new XmlDocument(); x3.LoadXml(r3.Cuerpo);
            var ns3 = Ns(x3);
            foreach (XmlNode resp in x3.SelectNodes("//d:response", ns3))
            {
                var nombre = resp.SelectSingleNode(".//d:displayname", ns3);
                var esCal = resp.SelectSingleNode(".//d:resourcetype/c:calendar", ns3) != null;
                var href = resp.SelectSingleNode("d:href", ns3);
                if (esCal && nombre != null && href != null && nombre.InnerText.Trim() == Nombre)
                    return new Uri(new Uri(r3.Url), href.InnerText.Trim()).ToString();
            }

            var nuevo = urlHome + Guid.NewGuid().ToString().ToUpperInvariant() + "/";
            var r4 = Pedir("MKCALENDAR", nuevo,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:mkcalendar xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\" " +
                "xmlns:ic=\"http://apple.com/ns/ical/\"><d:set><d:prop><d:displayname>" + Nombre + "</d:displayname>" +
                "<ic:calendar-color>#FF405CFF</ic:calendar-color><c:supported-calendar-component-set><c:comp name=\"VEVENT\"/>" +
                "</c:supported-calendar-component-set></d:prop></d:set></c:mkcalendar>", "application/xml; charset=utf-8");
            if (r4.Codigo != 201) throw new InvalidOperationException("No se pudo crear el calendario (" + r4.Codigo + ")");
            creado = true;
            return nuevo;
        }

        public List<Remoto> Listar(string urlCal)
        {
            var r = Pedir("REPORT", urlCal, "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:calendar-query xmlns:d=\"DAV:\" " +
                "xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/><c:calendar-data/></d:prop><c:filter>" +
                "<c:comp-filter name=\"VCALENDAR\"><c:comp-filter name=\"VEVENT\"/></c:comp-filter></c:filter></c:calendar-query>",
                "application/xml; charset=utf-8", "1");
            if (r.Codigo == 401) throw new UnauthorizedAccessException("Apple rechazó la contraseña específica de app (401).");
            if (r.Codigo == 404) throw new FileNotFoundException("El calendario ya no existe en iCloud");
            if (r.Codigo != 207) throw new InvalidOperationException("REPORT " + r.Codigo);
            var x = new XmlDocument(); x.LoadXml(r.Cuerpo);
            var ns = Ns(x);
            var lista = new List<Remoto>();
            foreach (XmlNode resp in x.SelectNodes("//d:response", ns))
            {
                var href = resp.SelectSingleNode("d:href", ns);
                var etag = resp.SelectSingleNode(".//d:getetag", ns);
                var datos = resp.SelectSingleNode(".//c:calendar-data", ns);
                if (href == null || datos == null || datos.InnerText.Trim().Length == 0) continue;
                lista.Add(new Remoto
                {
                    Href = new Uri(new Uri(r.Url), href.InnerText.Trim()).ToString(),
                    Etag = etag != null ? etag.InnerText.Trim() : "", Ics = datos.InnerText
                });
            }
            return lista;
        }
    }

    // ---------------------------------------------------- iCalendar (lo justo)
    sealed class Ics
    {
        public string Uid = "", Titulo = "", Fecha = "", Hora = "", Notas = "", Categoria = "";
        public bool Recurrente;

        static string Esc(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");
        }
        static string Desesc(string s)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    var n = s[++i];
                    sb.Append(n == 'n' || n == 'N' ? '\n' : n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        static void Linea(StringBuilder sb, string l)
        {
            // Plegado RFC 5545 (por caracteres, margen amplio para UTF-8).
            while (l.Length > 60) { sb.Append(l.Substring(0, 60)).Append("\r\n "); l = l.Substring(60); }
            sb.Append(l).Append("\r\n");
        }

        // curso: entregas del curso (día completo, avisos a las 9:00 del día antes y del mismo día).
        public static string Crear(string uid, string titulo, string fecha, string hora, string notas, string categoria, bool curso)
        {
            var d = DateTime.ParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            Linea(sb, "BEGIN:VCALENDAR"); Linea(sb, "VERSION:2.0"); Linea(sb, "PRODID:-//MiCalendario//ES"); Linea(sb, "CALSCALE:GREGORIAN");
            Linea(sb, "BEGIN:VEVENT");
            Linea(sb, "UID:" + uid);
            Linea(sb, "DTSTAMP:" + DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'"));
            Linea(sb, "SUMMARY:" + Esc(titulo));
            var diaCompleto = curso || string.IsNullOrEmpty(hora);
            if (diaCompleto)
            {
                Linea(sb, "DTSTART;VALUE=DATE:" + d.ToString("yyyyMMdd"));
                Linea(sb, "DTEND;VALUE=DATE:" + d.AddDays(1).ToString("yyyyMMdd"));
            }
            else
            {
                var ini = d.Add(TimeSpan.ParseExact(hora, "hh\\:mm", CultureInfo.InvariantCulture));
                var utc = DateTime.SpecifyKind(ini, DateTimeKind.Local).ToUniversalTime();
                Linea(sb, "DTSTART:" + utc.ToString("yyyyMMdd'T'HHmmss'Z'"));
                Linea(sb, "DTEND:" + utc.AddHours(1).ToString("yyyyMMdd'T'HHmmss'Z'"));
            }
            if (!string.IsNullOrEmpty(notas)) Linea(sb, "DESCRIPTION:" + Esc(notas));
            if (!string.IsNullOrEmpty(categoria)) Linea(sb, "CATEGORIES:" + Esc(categoria));
            if (diaCompleto)
            {
                Alarma(sb, titulo, "-PT15H"); // 9:00 del día antes
                Alarma(sb, titulo, "PT9H");   // 9:00 del mismo día
            }
            else Alarma(sb, titulo, "-PT30M");
            Linea(sb, "END:VEVENT");
            Linea(sb, "END:VCALENDAR");
            return sb.ToString();
        }

        static void Alarma(StringBuilder sb, string titulo, string trigger)
        {
            Linea(sb, "BEGIN:VALARM"); Linea(sb, "ACTION:DISPLAY"); Linea(sb, "DESCRIPTION:" + Esc(titulo));
            Linea(sb, "TRIGGER:" + trigger); Linea(sb, "END:VALARM");
        }

        // Lee el primer VEVENT (el maestro). Horas UTC -> hora local; con TZID se toma la hora tal cual
        // (el iPhone está en la zona de Madrid, igual que el PC).
        public static Ics Leer(string texto)
        {
            var lineas = new List<string>();
            foreach (var crudo in texto.Replace("\r\n", "\n").Split('\n'))
            {
                if ((crudo.StartsWith(" ") || crudo.StartsWith("\t")) && lineas.Count > 0) lineas[lineas.Count - 1] += crudo.Substring(1);
                else lineas.Add(crudo);
            }
            Ics e = null;
            var profundidad = 0;
            foreach (var l in lineas)
            {
                if (l == "BEGIN:VEVENT") { if (e != null) break; e = new Ics(); profundidad = 0; continue; }
                if (e == null) continue;
                if (l.StartsWith("BEGIN:")) { profundidad++; continue; }
                if (l.StartsWith("END:")) { if (l == "END:VEVENT") break; profundidad--; continue; }
                if (profundidad > 0) continue; // dentro de VALARM
                var dp = l.IndexOf(':');
                if (dp < 0) continue;
                var cab = l.Substring(0, dp);
                var valor = l.Substring(dp + 1);
                var nombre = cab.Split(';')[0].ToUpperInvariant();
                switch (nombre)
                {
                    case "UID": e.Uid = valor.Trim(); break;
                    case "SUMMARY": e.Titulo = Desesc(valor); break;
                    case "DESCRIPTION": e.Notas = Desesc(valor); break;
                    case "CATEGORIES": e.Categoria = Desesc(valor).Split(',')[0]; break;
                    case "RRULE": e.Recurrente = true; break;
                    case "DTSTART":
                        var v = valor.Trim();
                        if (v.Length == 8) e.Fecha = v.Substring(0, 4) + "-" + v.Substring(4, 2) + "-" + v.Substring(6, 2);
                        else if (v.Length >= 15)
                        {
                            var t = DateTime.ParseExact(v.Substring(0, 15), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
                            if (v.EndsWith("Z")) t = DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime();
                            e.Fecha = t.ToString("yyyy-MM-dd");
                            e.Hora = t.ToString("HH:mm");
                        }
                        break;
                }
            }
            return e;
        }
    }

    // ------------------------------------------------------------ sincronizador
    static class Sync
    {
        const int MinutosEntreRondas = 3;
        static readonly AutoResetEvent Aviso = new AutoResetEvent(false);
        static int enMarcha;
        public static volatile string Estado = "iPhone: sin conectar";
        public static string RutaEstado { get { return Path.Combine(Rutas.Datos, "icloud.json"); } }

        sealed class Item { public string Href = "", Etag = "", Hash = "", LocalId = "", Tipo = ""; public bool Ignorar; }
        sealed class EstadoSync { public string Calendario = ""; public Dictionary<string, Item> Items = new Dictionary<string, Item>(); }

        public static void Iniciar()
        {
            new Thread(() =>
            {
                Thread.Sleep(15000); // deja arrancar Windows y la red
                while (true)
                {
                    Ronda();
                    Aviso.WaitOne(TimeSpan.FromMinutes(MinutosEntreRondas));
                    Thread.Sleep(3000); // agrupa varios guardados seguidos de la web
                }
            }) { IsBackground = true, Name = "icloud" }.Start();
        }

        // Pide una ronda pronto (p. ej. tras guardar en la web).
        public static void Pedir() { Aviso.Set(); }

        static EstadoSync LeerEstado()
        {
            try
            {
                if (File.Exists(RutaEstado))
                    return new JavaScriptSerializer().Deserialize<EstadoSync>(File.ReadAllText(RutaEstado, Encoding.UTF8)) ?? new EstadoSync();
            }
            catch (Exception ex) { Datos.Log("icloud.json ilegible: " + ex.Message); }
            return new EstadoSync();
        }

        static void GuardarEstado(EstadoSync e)
        {
            Directory.CreateDirectory(Rutas.Datos);
            var tmp = RutaEstado + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(e), new UTF8Encoding(false));
            if (File.Exists(RutaEstado)) File.Replace(tmp, RutaEstado, null); else File.Move(tmp, RutaEstado);
        }

        public static void FijarCalendario(string url)
        {
            var e = LeerEstado();
            if (e.Calendario != url) { e = new EstadoSync { Calendario = url }; GuardarEstado(e); }
        }

        public static void Olvidar()
        {
            try { if (File.Exists(RutaEstado)) File.Delete(RutaEstado); } catch { }
            Estado = "iPhone: sin conectar";
        }

        static string Hash(string titulo, string fecha, string hora, string notas)
        {
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(titulo + "\u0001" + fecha + "\u0001" + hora + "\u0001" + notas)))
                    .Replace("-", "").Substring(0, 16);
        }

        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static string Limpio(string s) { return Regex.Replace(s ?? "", @"[^A-Za-z0-9_.@-]", "-"); }
        static string Cortar(string s, int n) { s = s ?? ""; return s.Length > n ? s.Substring(0, n) : s; }

        sealed class Local { public string Uid, Id, Titulo, Fecha, Hora, Notas, Categoria, Tipo; public string H { get { return Hash(Titulo, Fecha, Hora, Notas); } } }

        public static void Ronda()
        {
            if (Interlocked.Exchange(ref enMarcha, 1) == 1) return;
            try
            {
                string usuario, clave;
                if (!Credencial.Leer(out usuario, out clave)) { Estado = "iPhone: sin conectar"; return; }
                var est = LeerEstado();
                var dav = new CalDav(usuario, clave);
                clave = null;
                if (string.IsNullOrEmpty(est.Calendario))
                {
                    bool creado;
                    est = new EstadoSync { Calendario = dav.BuscarOCrearCalendario(out creado) };
                    GuardarEstado(est);
                    if (creado) Datos.Log("iCloud: creado el calendario \"" + CalDav.Nombre + "\"");
                }
                List<CalDav.Remoto> remotos;
                try { remotos = dav.Listar(est.Calendario); }
                catch (FileNotFoundException)
                {
                    // Lo borraron desde el iPhone: se vuelve a crear y se suben de nuevo los eventos.
                    bool creado;
                    est = new EstadoSync { Calendario = dav.BuscarOCrearCalendario(out creado) };
                    GuardarEstado(est);
                    remotos = dav.Listar(est.Calendario);
                }
                var cambios = Reconciliar(dav, est, remotos);
                Estado = "iPhone: sincronizado " + DateTime.Now.ToString("HH:mm") + (cambios > 0 ? " (" + cambios + " cambios)" : "");
            }
            catch (UnauthorizedAccessException ex) { Estado = "iPhone: contraseña rechazada"; Datos.Log("iCloud: " + ex.Message); }
            catch (WebException ex) { Estado = "iPhone: sin conexión (" + DateTime.Now.ToString("HH:mm") + ")"; Datos.Log("iCloud red: " + ex.Status); }
            catch (Exception ex) { Estado = "iPhone: error, mira app.log"; Datos.Log("iCloud: " + ex.GetType().Name + ": " + ex.Message); }
            finally { Interlocked.Exchange(ref enMarcha, 0); }
        }

        static int Reconciliar(CalDav dav, EstadoSync est, List<CalDav.Remoto> remotos)
        {
            var cambios = 0;
            var estadoCambiado = false;
            var remPorUid = new Dictionary<string, CalDav.Remoto>();
            var leidos = new Dictionary<string, Ics>();
            foreach (var r in remotos)
            {
                var ev = Ics.Leer(r.Ics);
                if (ev == null || ev.Uid.Length == 0) continue;
                remPorUid[ev.Uid] = r;
                leidos[ev.Uid] = ev;
            }
            // Seguridad: si iCloud devuelve de golpe mucho menos de lo esperado, no se borra nada en el PC.
            var desaparecidos = est.Items.Count(kv => kv.Value.Tipo == "propio" && !remPorUid.ContainsKey(kv.Key));
            var permitirBorrarLocal = desaparecidos <= 5 && !(remotos.Count == 0 && est.Items.Count > 0);
            if (!permitirBorrarLocal && desaparecidos > 0)
                Datos.Log("iCloud: faltan " + desaparecidos + " eventos en iCloud de golpe; no borro nada en el PC por si es un fallo.");
            var uidDeId = est.Items.Where(kv => kv.Value.LocalId.Length > 0)
                .GroupBy(kv => kv.Value.LocalId).ToDictionary(g => g.Key, g => g.First().Key);
            var subir = new List<Local>();
            var borrarRemoto = new List<string>();

            lock (Datos.Cerrojo)
            {
                // Estado local actual: eventos propios + entregas del curso pendientes.
                var propios = Datos.LeerPropios();
                var locales = new Dictionary<string, Local>();
                foreach (var p in propios)
                {
                    var id = Str(p, "id");
                    if (id.Length == 0 || !Datos.FechaRe.IsMatch(Str(p, "date"))) continue;
                    string uid;
                    if (!uidDeId.TryGetValue(id, out uid)) uid = "mc-" + Limpio(id);
                    locales[uid] = new Local { Uid = uid, Id = id, Titulo = Str(p, "title"), Fecha = Str(p, "date"), Hora = Str(p, "time"),
                                               Notas = Str(p, "notes"), Categoria = Str(p, "category"), Tipo = "propio" };
                }
                foreach (var t in Datos.Cargar().Where(x => x.EsCurso && x.Id.Length > 0))
                {
                    var uid = "curso-" + Limpio(t.Id);
                    locales[uid] = new Local { Uid = uid, Id = t.Id, Titulo = (t.Categoria == "Bases de Datos" ? "BD" : "LM") + " · " + t.Titulo,
                                               Fecha = t.Fecha.ToString("yyyy-MM-dd"), Hora = "", Notas = "Entrega del curso (" + t.Categoria + ")",
                                               Categoria = "CURSO", Tipo = "curso" };
                }

                var propiosNuevos = propios.Select(p => new Dictionary<string, object>(p)).ToList();
                var localCambiado = false;
                var todos = new HashSet<string>(locales.Keys);
                todos.UnionWith(remPorUid.Keys);
                todos.UnionWith(est.Items.Keys);

                foreach (var uid in todos)
                {
                    Local L; CalDav.Remoto R; Item S; Ics RE;
                    locales.TryGetValue(uid, out L);
                    remPorUid.TryGetValue(uid, out R);
                    est.Items.TryGetValue(uid, out S);
                    leidos.TryGetValue(uid, out RE);

                    if (L != null && R == null)
                    {
                        if (S == null) { subir.Add(L); continue; }
                        if (S.Ignorar && S.Hash == L.H) continue;
                        if (L.Tipo == "propio" && !permitirBorrarLocal) continue;
                        if (L.Tipo == "propio")
                        {
                            // Borrado en el iPhone -> se borra en el PC.
                            propiosNuevos.RemoveAll(p => Str(p, "id") == L.Id);
                            localCambiado = true; cambios++;
                            est.Items.Remove(uid); estadoCambiado = true;
                            Datos.Log("iCloud: borrado en el iPhone -> PC: " + L.Titulo);
                        }
                        else { S.Ignorar = true; S.Hash = L.H; S.Etag = ""; estadoCambiado = true; } // entrega del curso quitada del iPhone: no se reenvía
                    }
                    else if (L == null && R != null)
                    {
                        if (S != null || uid.StartsWith("curso-"))
                        {
                            borrarRemoto.Add(uid); // borrado (o entrega cerrada) en el PC -> se borra del iPhone
                            continue;
                        }
                        if (RE == null || RE.Recurrente || !Datos.FechaRe.IsMatch(RE.Fecha))
                        {
                            if (RE != null && RE.Recurrente && S == null)
                            {
                                est.Items[uid] = new Item { Href = R.Href, Etag = R.Etag, Ignorar = true, Tipo = "recurrente" };
                                estadoCambiado = true;
                                Datos.Log("iCloud: evento repetitivo del iPhone no importado: " + RE.Titulo);
                            }
                            continue;
                        }
                        // Nuevo desde el iPhone (o Siri) -> se añade al PC.
                        var id = uid.StartsWith("mc-") ? uid.Substring(3) : "ip-" + Hash(uid, "", "", "").ToLowerInvariant();
                        var nuevo = new Dictionary<string, object>
                        {
                            { "id", Cortar(id, 64) }, { "title", Cortar(RE.Titulo.Trim().Length > 0 ? RE.Titulo.Trim() : "(sin título)", 120) },
                            { "date", RE.Fecha }, { "time", RE.Hora }, { "category", Cortar(RE.Categoria.Length > 0 && RE.Categoria != "CURSO" ? RE.Categoria : "iPhone", 20) },
                            { "notes", Cortar(RE.Notas, 200) }
                        };
                        propiosNuevos.Add(nuevo);
                        localCambiado = true; cambios++;
                        est.Items[uid] = new Item { Href = R.Href, Etag = R.Etag, LocalId = (string)nuevo["id"], Tipo = "propio",
                            Hash = Hash((string)nuevo["title"], RE.Fecha, RE.Hora, (string)nuevo["notes"]) };
                        estadoCambiado = true;
                        Datos.Log("iCloud: nuevo desde el iPhone -> PC: " + nuevo["title"] + " (" + RE.Fecha + ")");
                    }
                    else if (L != null && R != null)
                    {
                        if (S == null)
                        {
                            // Sin historial (estado perdido): manda la versión del PC.
                            subir.Add(L); continue;
                        }
                        var remotoCambio = S.Etag.Length > 0 && S.Etag != R.Etag;
                        var localCambio = S.Hash != L.H;
                        if (S.Etag.Length == 0) { S.Etag = R.Etag; S.Href = R.Href; estadoCambiado = true; }
                        if (remotoCambio && RE != null && Datos.FechaRe.IsMatch(RE.Fecha))
                        {
                            S.Etag = R.Etag; S.Href = R.Href; estadoCambiado = true;
                            if (L.Tipo == "propio" && !RE.Recurrente)
                            {
                                // Cambiado en el iPhone -> el iPhone manda.
                                var p = propiosNuevos.FirstOrDefault(x => Str(x, "id") == L.Id);
                                if (p != null)
                                {
                                    p["title"] = Cortar(RE.Titulo.Trim().Length > 0 ? RE.Titulo.Trim() : L.Titulo, 120);
                                    p["date"] = RE.Fecha; p["time"] = RE.Hora; p["notes"] = Cortar(RE.Notas, 200);
                                    S.Hash = Hash((string)p["title"], RE.Fecha, RE.Hora, (string)p["notes"]);
                                    localCambiado = true; cambios++;
                                    Datos.Log("iCloud: cambiado en el iPhone -> PC: " + p["title"]);
                                }
                            }
                            else S.Hash = L.H;
                        }
                        else if (localCambio) subir.Add(L);
                    }
                    else if (S != null) { est.Items.Remove(uid); estadoCambiado = true; } // ya no está en ningún lado
                }

                if (localCambiado)
                {
                    string error;
                    if (!Datos.GuardarPropios(new JavaScriptSerializer().Serialize(propiosNuevos), out error))
                        Datos.Log("iCloud: no se pudo guardar en el PC: " + error);
                }
            }

            // Red fuera del cerrojo.
            foreach (var L in subir)
            {
                Item S;
                est.Items.TryGetValue(L.Uid, out S);
                CalDav.Remoto R;
                remPorUid.TryGetValue(L.Uid, out R);
                var href = R != null ? R.Href : (S != null && S.Href.Length > 0 ? S.Href : est.Calendario + L.Uid + ".ics");
                var ics = Ics.Crear(L.Uid, L.Titulo, L.Fecha, L.Hora, L.Notas, L.Categoria, L.Tipo == "curso");
                var resp = dav.Pedir("PUT", href, ics, "text/calendar; charset=utf-8", null,
                                     R != null ? R.Etag : null, R == null ? "*" : null);
                if (resp.Codigo == 401) throw new UnauthorizedAccessException("401 al subir");
                if (resp.Codigo == 412) continue; // cambió a la vez en el iPhone: la próxima ronda lo resuelve
                if (resp.Codigo != 201 && resp.Codigo != 204 && resp.Codigo != 200) { Datos.Log("iCloud: PUT " + resp.Codigo + " en " + L.Titulo); continue; }
                est.Items[L.Uid] = new Item { Href = href, Etag = resp.Etag ?? "", Hash = L.H, LocalId = L.Tipo == "propio" ? L.Id : "", Tipo = L.Tipo };
                estadoCambiado = true; cambios++;
            }
            foreach (var uid in borrarRemoto)
            {
                var R = remPorUid[uid];
                var resp = dav.Pedir("DELETE", R.Href, null, null, null, R.Etag);
                if (resp.Codigo == 401) throw new UnauthorizedAccessException("401 al borrar");
                if (resp.Codigo == 412) continue;
                if (resp.Codigo >= 300 && resp.Codigo != 404) { Datos.Log("iCloud: DELETE " + resp.Codigo); continue; }
                est.Items.Remove(uid);
                estadoCambiado = true; cambios++;
            }
            if (estadoCambiado) GuardarEstado(est);
            return cambios;
        }
    }

    // --------------------------------------------------- ventana "Conectar iPhone"
    sealed class ConectarIphone : Form
    {
        readonly TextBox usuario = new TextBox(), clave = new TextBox();
        readonly Label estado;
        readonly Button bConectar, bQuitar;

        public ConectarIphone()
        {
            Text = "Mi calendario · Conectar iPhone";
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            BackColor = Estilo.Panel; ForeColor = Estilo.Tinta; Width = 480; Height = 400; Padding = new Padding(20, 16, 20, 16);
            Font = Estilo.F(9f);

            string u, c;
            var conectado = Credencial.Leer(out u, out c);
            c = null;
            Func<string, Label> eti = t => Estilo.Etiqueta(t, Estilo.F(8f, FontStyle.Bold), Estilo.Gris, 22);
            foreach (var t in new[] { usuario, clave })
            {
                t.Dock = DockStyle.Top; t.BackColor = Estilo.Campo; t.ForeColor = Estilo.Cian; t.BorderStyle = BorderStyle.FixedSingle; t.Font = Estilo.F(10f);
            }
            clave.UseSystemPasswordChar = true;
            if (conectado) usuario.Text = u;
            estado = Estilo.Etiqueta(conectado ? "Conectado. " + Sync.Estado : "Sin conectar.", Estilo.F(9f), conectado ? Estilo.Verde : Estilo.Gris, 60);
            var ayuda = Estilo.Etiqueta("Usa una CONTRASEÑA ESPECÍFICA DE APP (account.apple.com > Inicio de sesión y seguridad), " +
                "no la contraseña normal. Se guarda cifrada en el Administrador de credenciales de Windows.", Estilo.F(8.5f), Estilo.Tinta, 58);
            var botones = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 40, BackColor = Color.Transparent };
            bConectar = Estilo.Boton("Conectar", true);
            bQuitar = Estilo.Boton("Desconectar", false);
            bQuitar.Enabled = conectado;
            bConectar.Click += (s, e) => Conectar();
            bQuitar.Click += (s, e) =>
            {
                Credencial.Borrar(); Sync.Olvidar();
                estado.Text = "Desconectado. El calendario sigue en iCloud; bórralo desde el iPhone si no lo quieres.";
                estado.ForeColor = Estilo.Gris; bQuitar.Enabled = false; clave.Text = "";
            };
            botones.Controls.Add(bConectar); botones.Controls.Add(bQuitar);
            Controls.Add(estado); Controls.Add(botones);
            Controls.Add(Espacio()); Controls.Add(clave); Controls.Add(eti("CONTRASEÑA ESPECÍFICA DE APP (xxxx-xxxx-xxxx-xxxx)"));
            Controls.Add(Espacio()); Controls.Add(usuario); Controls.Add(eti("APPLE ID (correo)"));
            Controls.Add(ayuda);
            Controls.Add(Estilo.Etiqueta("■ GHOST//CALENDARIO  ·  iPHONE (iCLOUD)", Estilo.F(8f, FontStyle.Bold), Estilo.Rojo, 28));
            AcceptButton = bConectar;
        }

        static Control Espacio() { return new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Color.Transparent }; }

        void Conectar()
        {
            var u = usuario.Text.Trim();
            var c = Regex.Replace(clave.Text, @"\s", "");
            if (!u.Contains("@")) { Mostrar("Escribe tu Apple ID (el correo).", Estilo.Rosa); return; }
            if (c.Length < 16) { Mostrar("Pega la contraseña específica de app (16 letras).", Estilo.Rosa); return; }
            bConectar.Enabled = false;
            Mostrar("Conectando con iCloud…", Estilo.Cian);
            new Thread(() =>
            {
                string msg; var ok = false;
                try
                {
                    bool creado;
                    var url = new CalDav(u, c).BuscarOCrearCalendario(out creado);
                    if (!Credencial.Guardar(u, c)) throw new InvalidOperationException("Windows no dejó guardar la credencial.");
                    Sync.FijarCalendario(url);
                    msg = (creado ? "Hecho. He creado el calendario \"" : "Hecho. Uso tu calendario \"") + CalDav.Nombre +
                          "\" de iCloud. En unos segundos verás tus eventos en el iPhone.";
                    ok = true;
                }
                catch (UnauthorizedAccessException) { msg = "Apple ha rechazado el correo o la contraseña. Revisa que sea una contraseña específica de app."; }
                catch (WebException ex) { msg = "No hay conexión con iCloud (" + ex.Status + ")."; }
                catch (Exception ex) { msg = "Error: " + ex.Message; }
                c = null;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        Mostrar(msg, ok ? Estilo.Verde : Estilo.Rosa);
                        bConectar.Enabled = true; bQuitar.Enabled = ok || bQuitar.Enabled;
                        if (ok) { clave.Text = ""; Sync.Pedir(); }
                    }));
                }
                catch { }
            }) { IsBackground = true }.Start();
        }

        void Mostrar(string t, Color col) { estado.Text = t; estado.ForeColor = col; }
    }
}
