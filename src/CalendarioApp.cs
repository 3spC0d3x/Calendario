// Mi calendario — app de bandeja (junto al reloj) para Windows.
// - Icono con el número del día; clic: mini calendario + próximos eventos.
// - Avisos emergentes el día antes (y el mismo día) de cada entrega o evento.
// - Sirve web\index.html en http://127.0.0.1:47321/ y guarda los eventos propios
//   en datos\eventos.json, así la web y la app comparten los mismos datos.
// Sin dependencias: .NET Framework 4 que trae Windows. Compilar con build.cmd.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MiCalendario
{
    // ---------------------------------------------------------------- modelo
    sealed class Evento
    {
        public DateTime Fecha;
        public string Id = "", Titulo = "", Categoria = "", Hora = "", Notas = "";
        public bool EsCurso;
        public string Texto
        {
            get
            {
                var h = string.IsNullOrEmpty(Hora) ? "" : Hora + " · ";
                var c = EsCurso ? (Categoria == "Bases de Datos" ? "BD" : "PR") : Categoria;
                return h + c + " · " + Titulo;
            }
        }
    }

    static class Rutas
    {
        public static readonly string Base = BuscarBase();
        public static string Web { get { return Path.Combine(Base, "web", "index.html"); } }
        public static string Datos { get { return Path.Combine(Base, "datos"); } }
        public static string Eventos { get { return Path.Combine(Datos, "eventos.json"); } }
        public static string Avisos { get { return Path.Combine(Datos, "avisos.json"); } }
        public const int Puerto = 47321;
        public static string Url { get { return "http://127.0.0.1:" + Puerto + "/"; } }

        // El .exe vive en bin\; la carpeta del proyecto es la que contiene web\index.html.
        static string BuscarBase()
        {
            var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            for (var i = 0; d != null && i < 3; i++, d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "web", "index.html"))) return d.FullName;
            return AppDomain.CurrentDomain.BaseDirectory;
        }
    }

    static class Datos
    {
        public static readonly object Cerrojo = new object();
        static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
        static readonly Regex TareaRe = new Regex(@"\['([a-z0-9-]+)','([^']+)','([^']+)','(\d{2}/\d{2}/\d{4})'\]");
        static readonly Regex EstadoRe = new Regex(@"'([a-z0-9-]+)':\{status:'([^']+)'");
        public static readonly Regex FechaRe = new Regex(@"^\d{4}-\d{2}-\d{2}$");
        static readonly string[] Cerradas = { "Calificado", "Completado", "Enviado", "Vencido" };

        // Entregas del curso pendientes (leídas de la web) + eventos propios (datos\eventos.json).
        public static List<Evento> Cargar()
        {
            var lista = new List<Evento>();
            try
            {
                var html = File.ReadAllText(Rutas.Web, Encoding.UTF8);
                var estado = EstadoRe.Matches(html).Cast<Match>()
                    .GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => g.First().Groups[2].Value);
                foreach (Match m in TareaRe.Matches(html))
                {
                    string st;
                    estado.TryGetValue(m.Groups[1].Value, out st);
                    if (st != null && Cerradas.Contains(st)) continue;
                    lista.Add(new Evento
                    {
                        Fecha = DateTime.ParseExact(m.Groups[4].Value, "dd/MM/yyyy", Es),
                        Categoria = m.Groups[2].Value, Titulo = m.Groups[3].Value,
                        Hora = "23:59", EsCurso = true, Id = m.Groups[1].Value
                    });
                }
            }
            catch (Exception ex) { Log("No se pudo leer la web: " + ex.Message); }

            foreach (var e in LeerPropios())
            {
                DateTime f;
                if (!DateTime.TryParseExact(Str(e, "date"), "yyyy-MM-dd", Es, DateTimeStyles.None, out f)) continue;
                lista.Add(new Evento
                {
                    Fecha = f, Titulo = Str(e, "title"), Categoria = Str(e, "category"),
                    Hora = Str(e, "time"), Notas = Str(e, "notes"), Id = Str(e, "id")
                });
            }
            return lista.OrderBy(e => e.Fecha).ThenBy(e => e.Hora).ThenBy(e => e.Titulo).ToList();
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? v.ToString() : "";
        }

        public static List<Dictionary<string, object>> LeerPropios()
        {
            lock (Cerrojo)
            {
                try
                {
                    if (!File.Exists(Rutas.Eventos)) return new List<Dictionary<string, object>>();
                    var v = new JavaScriptSerializer().Deserialize<List<Dictionary<string, object>>>(
                        File.ReadAllText(Rutas.Eventos, Encoding.UTF8));
                    return v ?? new List<Dictionary<string, object>>();
                }
                catch (Exception ex)
                {
                    Log("eventos.json ilegible: " + ex.Message);
                    return new List<Dictionary<string, object>>();
                }
            }
        }

        public static string LeerPropiosJson()
        {
            lock (Cerrojo)
                return File.Exists(Rutas.Eventos) ? File.ReadAllText(Rutas.Eventos, Encoding.UTF8) : "[]";
        }

        // Valida y guarda (escritura atómica con copia .bak del estado anterior).
        public static bool GuardarPropios(string json, out string error)
        {
            error = null;
            List<Dictionary<string, object>> lista;
            try { lista = new JavaScriptSerializer().Deserialize<List<Dictionary<string, object>>>(json); }
            catch { error = "JSON no válido"; return false; }
            if (lista == null || lista.Count > 5000) { error = "Lista no válida"; return false; }
            var limpia = new List<Dictionary<string, object>>();
            foreach (var e in lista)
            {
                var t = Str(e, "title").Trim();
                var f = Str(e, "date");
                if (t.Length == 0 || !FechaRe.IsMatch(f)) continue;
                var h = Str(e, "time");
                limpia.Add(new Dictionary<string, object>
                {
                    { "id", Cortar(Str(e, "id"), 64) }, { "title", Cortar(t, 120) }, { "date", f },
                    { "time", Regex.IsMatch(h, @"^\d{2}:\d{2}$") ? h : "" },
                    { "category", Cortar(Str(e, "category"), 20) }, { "notes", Cortar(Str(e, "notes"), 200) }
                });
            }
            var salida = new JavaScriptSerializer().Serialize(limpia);
            lock (Cerrojo)
            {
                Directory.CreateDirectory(Rutas.Datos);
                var tmp = Rutas.Eventos + ".tmp";
                File.WriteAllText(tmp, salida, new UTF8Encoding(false));
                if (File.Exists(Rutas.Eventos)) File.Replace(tmp, Rutas.Eventos, Rutas.Eventos + ".bak");
                else File.Move(tmp, Rutas.Eventos);
            }
            return true;
        }

        static string Cortar(string s, int n) { return s.Length > n ? s.Substring(0, n) : s; }

        public static void Log(string msg)
        {
            try
            {
                Directory.CreateDirectory(Rutas.Datos);
                File.AppendAllText(Path.Combine(Rutas.Datos, "app.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }
    }

    // ------------------------------------------------- servidor local (solo 127.0.0.1)
    sealed class Servidor
    {
        TcpListener escucha;
        public bool Activo { get; private set; }

        public void Iniciar()
        {
            try
            {
                escucha = new TcpListener(IPAddress.Loopback, Rutas.Puerto);
                escucha.Start();
                Activo = true;
                new Thread(Bucle) { IsBackground = true, Name = "http" }.Start();
            }
            catch (Exception ex) { Datos.Log("Servidor no iniciado: " + ex.Message); }
        }

        public void Parar() { try { if (escucha != null) escucha.Stop(); } catch { } }

        void Bucle()
        {
            while (true)
            {
                TcpClient c;
                try { c = escucha.AcceptTcpClient(); } catch { return; }
                ThreadPool.QueueUserWorkItem(_ => Atender(c));
            }
        }

        static void Atender(TcpClient cliente)
        {
            using (cliente)
            {
                try
                {
                    var ns = cliente.GetStream();
                    ns.ReadTimeout = 5000;
                    var cab = LeerCabecera(ns);
                    if (cab == null) return;
                    var lineas = cab.Split(new[] { "\r\n" }, StringSplitOptions.None);
                    var partes = lineas[0].Split(' ');
                    if (partes.Length < 2) return;
                    string metodo = partes[0], ruta = partes[1].Split('?')[0];
                    var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var l in lineas.Skip(1))
                    {
                        var i = l.IndexOf(':');
                        if (i > 0) h[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim();
                    }

                    // Protección frente a otras webs (DNS rebinding / CSRF): solo nuestro host y origen.
                    string host, origen;
                    h.TryGetValue("Host", out host);
                    var validos = new[] { "127.0.0.1:" + Rutas.Puerto, "localhost:" + Rutas.Puerto };
                    if (host == null || !validos.Contains(host.ToLowerInvariant())) { Responder(ns, 403, "text/plain", "Prohibido"); return; }
                    if (h.TryGetValue("Origin", out origen) && !validos.Any(v => origen.Equals("http://" + v, StringComparison.OrdinalIgnoreCase)))
                    { Responder(ns, 403, "text/plain", "Origen no permitido"); return; }

                    if (metodo == "GET" && (ruta == "/" || ruta == "/index.html"))
                        Responder(ns, 200, "text/html; charset=utf-8", File.ReadAllText(Rutas.Web, Encoding.UTF8));
                    else if (metodo == "GET" && ruta == "/api/eventos")
                        Responder(ns, 200, "application/json; charset=utf-8", Datos.LeerPropiosJson());
                    else if (metodo == "PUT" && ruta == "/api/eventos")
                    {
                        string ct, cl;
                        int largo;
                        if (!h.TryGetValue("Content-Type", out ct) || !ct.StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
                        { Responder(ns, 415, "text/plain", "Se espera JSON"); return; }
                        if (!h.TryGetValue("Content-Length", out cl) || !int.TryParse(cl, out largo) || largo < 0 || largo > 2000000)
                        { Responder(ns, 413, "text/plain", "Tamaño no válido"); return; }
                        var cuerpo = LeerCuerpo(ns, largo);
                        string error;
                        if (Datos.GuardarPropios(cuerpo, out error)) { Responder(ns, 200, "application/json", "{\"ok\":true}"); Sync.Pedir(); }
                        else Responder(ns, 400, "text/plain", error);
                    }
                    else Responder(ns, 404, "text/plain", "No encontrado");
                }
                catch (Exception ex) { Datos.Log("HTTP: " + ex.Message); }
            }
        }

        static string LeerCabecera(NetworkStream ns)
        {
            var buf = new List<byte>(1024);
            while (buf.Count < 16384)
            {
                var b = ns.ReadByte();
                if (b < 0) return null;
                buf.Add((byte)b);
                var n = buf.Count;
                if (n >= 4 && buf[n - 4] == 13 && buf[n - 3] == 10 && buf[n - 2] == 13 && buf[n - 1] == 10)
                    return Encoding.ASCII.GetString(buf.ToArray(), 0, n - 4);
            }
            return null;
        }

        static string LeerCuerpo(NetworkStream ns, int largo)
        {
            var datos = new byte[largo];
            int leidos = 0;
            while (leidos < largo)
            {
                var r = ns.Read(datos, leidos, largo - leidos);
                if (r <= 0) break;
                leidos += r;
            }
            return Encoding.UTF8.GetString(datos, 0, leidos);
        }

        static void Responder(NetworkStream ns, int codigo, string tipo, string cuerpo)
        {
            var b = Encoding.UTF8.GetBytes(cuerpo);
            var cab = "HTTP/1.1 " + codigo + " " + (codigo == 200 ? "OK" : "Error") + "\r\n" +
                      "Content-Type: " + tipo + "\r\nContent-Length: " + b.Length + "\r\n" +
                      "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(cab);
            ns.Write(hb, 0, hb.Length);
            ns.Write(b, 0, b.Length);
        }
    }

    // ------------------------------------------------------------- estilo GHOST//IDE
    static class Estilo
    {
        public static readonly Color Fondo = C("#030509"), Panel = C("#0a0c12"), Panel2 = C("#0d1018"), Campo = C("#05070b"),
            Tinta = C("#e6e8ee"), Gris = C("#7d8294"), Cian = C("#55f6ff"), Linea = C("#1b1d28"), Granate = C("#3a1420"),
            Rojo = C("#ff405c"), Amarillo = C("#f5e642"), Verde = C("#3dff8b"), Rosa = C("#ff7d90");
        public static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
        static readonly string Mono = Familia("Consolas", "Cascadia Mono", "Courier New");
        static readonly string Disp = Familia("Bahnschrift SemiCondensed", "Bahnschrift", "Segoe UI");
        static Color C(string h) { return ColorTranslator.FromHtml(h); }
        static string Familia(params string[] f)
        {
            var hay = new HashSet<string>(FontFamily.Families.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
            return f.FirstOrDefault(hay.Contains) ?? "Segoe UI";
        }
        public static Font F(float t, FontStyle s = FontStyle.Regular) { return new Font(Mono, t, s); }
        public static Font T(float t) { return new Font(Disp, t, FontStyle.Bold); }
        public static string Cap(string s) { return s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1); }
        public static string Dia(DateTime d) { return Cap(d.ToString("dddd, d 'de' MMMM", Es)); }
        public static Color ColorDe(Evento e)
        {
            if (e.EsCurso) return e.Categoria == "Bases de Datos" ? Verde : Cian;
            switch (e.Categoria) { case "Estudio": return Amarillo; case "Trabajo": return C("#c5c9d6"); case "Salud": return C("#8fa9ff"); case "Otro": return C("#cfa3ff"); default: return Rosa; }
        }

        public static Button Boton(string texto, bool primario)
        {
            var b = new Button
            {
                Text = texto.ToUpperInvariant(), FlatStyle = FlatStyle.Flat, Font = F(8.5f, FontStyle.Bold), Height = 30, Cursor = Cursors.Hand,
                BackColor = primario ? Amarillo : Panel2, ForeColor = primario ? C("#16140a") : Tinta, AutoSize = true,
                Padding = new Padding(10, 0, 10, 0), Margin = new Padding(6, 0, 0, 0), UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderColor = primario ? Amarillo : Granate;
            b.FlatAppearance.MouseOverBackColor = primario ? C("#fff27a") : C("#151a24");
            return b;
        }

        public static Label Etiqueta(string t, Font f, Color c, int alto)
        {
            return new Label { Text = t, Font = f, ForeColor = c, BackColor = Color.Transparent, Dock = DockStyle.Top, Height = alto, AutoEllipsis = true };
        }

        // Ventana sin bordes pegada a la esquina inferior derecha (encima de la barra de tareas).
        public static void Esquina(Form f)
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            f.Location = new Point(area.Right - f.Width - 12, area.Bottom - f.Height - 12);
        }

        // Marco angular: borde granate, esquina superior derecha cortada y marca cian arriba a la izquierda.
        public static void Marco(Graphics g, Size s, Color borde)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(Panel);
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, s.Width, 70), C("#1b0910"), Panel, 90f))
                g.FillRectangle(bg, 0, 0, s.Width, 70);
            using (var scan = new Pen(Color.FromArgb(6, 255, 255, 255)))
                for (var y = 0; y < s.Height; y += 3) g.DrawLine(scan, 0, y, s.Width, y);
            const int c = 14;
            var pts = new[] { new Point(0, 0), new Point(s.Width - c - 1, 0), new Point(s.Width - 1, c), new Point(s.Width - 1, s.Height - 1), new Point(0, s.Height - 1) };
            using (var p = new Pen(borde)) g.DrawPolygon(p, pts);
            using (var b = new SolidBrush(Cian)) g.FillRectangle(b, 0, 0, 28, 2);
        }

        public static Region Recorte(Size s)
        {
            const int c = 14;
            using (var gp = new GraphicsPath())
            {
                gp.AddPolygon(new[] { new Point(0, 0), new Point(s.Width - c, 0), new Point(s.Width, c), new Point(s.Width, s.Height), new Point(0, s.Height) });
                return new Region(gp);
            }
        }
    }

    // ------------------------------------------------------ aviso emergente
    sealed class Aviso : Form
    {
        public Aviso(string titulo, IList<Evento> eventos, Action abrir)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; BackColor = Estilo.Panel;
            StartPosition = FormStartPosition.Manual; DoubleBuffered = true; Width = 400;
            Padding = new Padding(20, 14, 18, 14);

            var cab = Estilo.Etiqueta("■ GHOST//CALENDARIO  ·  AVISO", Estilo.F(7.5f, FontStyle.Bold), Estilo.Rojo, 20);
            var tit = Estilo.Etiqueta(titulo.ToUpperInvariant(), Estilo.T(13f), Estilo.Tinta, 50);
            var lineas = eventos.Take(6).Select(e => { var t = "> " + e.Texto; return t.Length > 46 ? t.Substring(0, 45) + "…" : t; }).ToList();
            if (eventos.Count > 6) lineas.Add("  … y " + (eventos.Count - 6) + " más");
            var cuerpo = Estilo.Etiqueta(string.Join(Environment.NewLine, lineas), Estilo.F(9f), Estilo.Cian, 19 * Math.Max(1, lineas.Count) + 8);
            var botones = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 38, Padding = new Padding(0, 6, 0, 0), BackColor = Color.Transparent };
            var bAbrir = Estilo.Boton("Abrir calendario", true);
            var bCerrar = Estilo.Boton("Entendido", false);
            bAbrir.Click += (s, e) => { abrir(); Close(); };
            bCerrar.Click += (s, e) => Close();
            botones.Controls.Add(bAbrir); botones.Controls.Add(bCerrar);
            Controls.Add(botones); Controls.Add(cuerpo); Controls.Add(tit); Controls.Add(cab);
            Height = 14 + 20 + 50 + cuerpo.Height + 38 + 14 + 6;
            Region = Estilo.Recorte(Size);
            Estilo.Esquina(this);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Estilo.Marco(e.Graphics, ClientSize, Estilo.Rojo);
            using (var b = new SolidBrush(Estilo.Rojo)) e.Graphics.FillRectangle(b, 0, 0, 4, ClientSize.Height);
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/ | 0x8 /*TOPMOST*/; return cp; }
        }
    }

    // ------------------------------------------- mes dibujado a mano (tema oscuro)
    sealed class MesGhost : Control
    {
        DateTime mes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        public DateTime? Elegido;
        public HashSet<DateTime> ConEventos = new HashSet<DateTime>();
        public event Action<DateTime> DiaElegido;
        const int Cab = 30, Sem = 20;

        public MesGhost() { DoubleBuffered = true; Height = Cab + Sem + 6 * 24 + 4; Cursor = Cursors.Hand; }

        public void IrAHoy() { mes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); Elegido = null; Invalidate(); }

        Rectangle Celda(int i)
        {
            float w = Width / 7f;
            return new Rectangle((int)(i % 7 * w), Cab + Sem + i / 7 * 24, (int)w - 2, 22);
        }

        DateTime Inicio { get { return mes.AddDays(-(((int)mes.DayOfWeek + 6) % 7)); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Estilo.Panel);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var fmtC = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            using (var ft = Estilo.T(12f))
                TextRenderer.DrawText(g, mes.ToString("MMMM yyyy", Estilo.Es).ToUpperInvariant(), ft, new Rectangle(28, 0, Width - 56, Cab), Estilo.Tinta, fmtC);
            using (var fb = Estilo.F(11f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, "‹", fb, new Rectangle(0, 0, 28, Cab), Estilo.Cian, fmtC);
                TextRenderer.DrawText(g, "›", fb, new Rectangle(Width - 28, 0, 28, Cab), Estilo.Cian, fmtC);
            }
            using (var fs = Estilo.F(7.5f, FontStyle.Bold))
            {
                var dias = new[] { "LU", "MA", "MI", "JU", "VI", "SA", "DO" };
                float w = Width / 7f;
                for (int i = 0; i < 7; i++)
                    TextRenderer.DrawText(g, dias[i], fs, new Rectangle((int)(i * w), Cab, (int)w - 2, Sem), i >= 5 ? Estilo.Rosa : Estilo.Gris, fmtC);
            }
            using (var fd = Estilo.F(9f))
            using (var fdb = Estilo.F(9f, FontStyle.Bold))
            {
                for (int i = 0; i < 42; i++)
                {
                    var d = Inicio.AddDays(i);
                    var r = Celda(i);
                    bool fuera = d.Month != mes.Month, hoy = d == DateTime.Today, sel = Elegido == d, ev = ConEventos.Contains(d);
                    if (hoy) using (var b = new SolidBrush(Estilo.Cian)) g.FillRectangle(b, r);
                    else using (var b = new SolidBrush(fuera ? Estilo.Campo : Estilo.Panel2)) g.FillRectangle(b, r);
                    if (sel) using (var p = new Pen(Estilo.Rojo)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                    var col = hoy ? Estilo.Fondo : fuera ? C(60, 65, 80) : ev ? Estilo.Amarillo : Estilo.Tinta;
                    TextRenderer.DrawText(g, d.Day.ToString(), ev || hoy ? fdb : fd, r, col, fmtC);
                    if (ev && !hoy) using (var b = new SolidBrush(Estilo.Amarillo)) g.FillRectangle(b, r.Right - 5, r.Y + 3, 3, 3);
                }
            }
        }

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Y < Cab)
            {
                if (e.X < 28) { mes = mes.AddMonths(-1); Invalidate(); }
                else if (e.X > Width - 28) { mes = mes.AddMonths(1); Invalidate(); }
                return;
            }
            for (int i = 0; i < 42; i++)
                if (Celda(i).Contains(e.Location))
                {
                    var d = Inicio.AddDays(i);
                    Elegido = d;
                    if (d.Month != mes.Month) mes = new DateTime(d.Year, d.Month, 1);
                    Invalidate();
                    if (DiaElegido != null) DiaElegido(d);
                    return;
                }
        }
    }

    // ------------------------------------------------------ mini calendario
    sealed class Mini : Form
    {
        readonly MesGhost mes;
        readonly Label hoy, titLista;
        readonly ListBox lista;
        List<Evento> eventos = new List<Evento>();
        DateTime? diaElegido;

        public Mini(Action abrir)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            BackColor = Estilo.Panel; DoubleBuffered = true; Size = new Size(340, 560); Padding = new Padding(16, 12, 16, 12);

            var cab = Estilo.Etiqueta("■ GHOST//CALENDARIO", Estilo.F(7.5f, FontStyle.Bold), Estilo.Cian, 18);
            hoy = Estilo.Etiqueta("", Estilo.T(13f), Estilo.Tinta, 32);
            mes = new MesGhost { Dock = DockStyle.Top };
            var sep = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Color.Transparent };
            titLista = Estilo.Etiqueta("", Estilo.T(10.5f), Estilo.Tinta, 26);
            titLista.TextAlign = ContentAlignment.BottomLeft;
            var raya = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = Estilo.Linea };
            raya.Paint += (s, e) => { using (var b = new SolidBrush(Estilo.Rojo)) e.Graphics.FillRectangle(b, 0, 0, 40, 2); };
            lista = new ListBox
            {
                Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 40,
                Font = Estilo.F(9f), IntegralHeight = false, SelectionMode = SelectionMode.None, BackColor = Estilo.Panel
            };
            lista.DrawItem += Dibujar;
            var botones = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0), BackColor = Color.Transparent };
            var bAbrir = Estilo.Boton("Abrir calendario", true);
            var bHoy = Estilo.Boton("Hoy", false);
            bAbrir.Click += (s, e) => { Hide(); abrir(); };
            bHoy.Click += (s, e) => { diaElegido = null; mes.IrAHoy(); Rellenar(); };
            botones.Controls.Add(bAbrir); botones.Controls.Add(bHoy);
            mes.DiaElegido += d => { diaElegido = d; Rellenar(); };

            Controls.Add(lista); Controls.Add(raya); Controls.Add(titLista); Controls.Add(sep); Controls.Add(mes); Controls.Add(hoy); Controls.Add(cab); Controls.Add(botones);
            Region = Estilo.Recorte(Size);
            Deactivate += (s, e) => Hide();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { Estilo.Marco(e.Graphics, ClientSize, Estilo.Granate); }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x8; return cp; }
        }

        public void Mostrar(List<Evento> evs)
        {
            eventos = evs;
            diaElegido = null;
            mes.ConEventos = new HashSet<DateTime>(evs.Select(e => e.Fecha));
            mes.IrAHoy();
            Rellenar();
            Estilo.Esquina(this);
            Show(); Activate();
        }

        void Rellenar()
        {
            hoy.Text = "HOY · " + Estilo.Dia(DateTime.Today).ToUpperInvariant();
            IEnumerable<Evento> sel;
            if (diaElegido.HasValue)
            {
                titLista.Text = Estilo.Dia(diaElegido.Value).ToUpperInvariant();
                sel = eventos.Where(e => e.Fecha == diaElegido.Value);
            }
            else
            {
                titLista.Text = "PRÓXIMOS EVENTOS";
                sel = eventos.Where(e => e.Fecha >= DateTime.Today).Take(30);
            }
            lista.Items.Clear();
            foreach (var e in sel) lista.Items.Add(e);
            if (lista.Items.Count == 0) lista.Items.Add(diaElegido.HasValue ? "// nada este día" : "// todo al día");
        }

        void Dibujar(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var g = e.Graphics;
            using (var bg = new SolidBrush(Estilo.Panel)) g.FillRectangle(bg, e.Bounds);
            var ev = lista.Items[e.Index] as Evento;
            if (ev == null)
            {
                TextRenderer.DrawText(g, lista.Items[e.Index].ToString(), lista.Font, e.Bounds, Estilo.Gris, TextFormatFlags.VerticalCenter);
                return;
            }
            var dias = (ev.Fecha - DateTime.Today).Days;
            var cuando = dias == 0 ? "HOY" : dias == 1 ? "MAÑANA" : ev.Fecha.ToString("ddd d MMM", Estilo.Es).Replace(".", "").ToUpperInvariant();
            using (var b = new SolidBrush(Estilo.ColorDe(ev))) g.FillRectangle(b, e.Bounds.X, e.Bounds.Y + 7, 3, e.Bounds.Height - 14);
            using (var p = new Pen(Estilo.Linea)) g.DrawLine(p, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var r1 = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 4, e.Bounds.Width - 12, 18);
            var r2 = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 21, e.Bounds.Width - 12, 16);
            using (var fb = Estilo.F(9f, FontStyle.Bold))
                TextRenderer.DrawText(g, ev.Titulo, fb, r1, Estilo.Tinta, TextFormatFlags.EndEllipsis);
            var detalle = cuando + (string.IsNullOrEmpty(ev.Hora) ? "" : " · " + ev.Hora) + " · " + (ev.EsCurso ? "CURSO " + ev.Categoria : ev.Categoria);
            using (var fs = Estilo.F(7.5f))
                TextRenderer.DrawText(g, detalle, fs, r2, dias <= 1 ? Estilo.Rojo : Estilo.ColorDe(ev), TextFormatFlags.EndEllipsis);
        }
    }

    // Sonido del aviso: "pop" suave de dos notas (sinusoides con ataque rápido y caída
    // exponencial), sintetizado en memoria; no necesita archivos ni descargas.
    static class Sonido
    {
        static byte[] wav;

        public static void Pop()
        {
            try
            {
                if (wav == null) wav = Generar();
                var sp = new SoundPlayer(new MemoryStream(wav));
                sp.Play();
            }
            catch (Exception ex) { Datos.Log("Sonido: " + ex.Message); }
        }

        static byte[] Generar()
        {
            const int hz = 44100;
            var muestras = new float[(int)(hz * 0.55)];
            // nota (inicio s, frecuencia, volumen, caída)
            Nota(muestras, hz, 0.00, 784.0, 0.32, 22);   // sol
            Nota(muestras, hz, 0.09, 1174.7, 0.26, 16);  // re, una quinta arriba: suena a "pling" agradable
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            int datos = muestras.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + datos); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(hz); w.Write(hz * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(datos);
            foreach (var m in muestras) w.Write((short)(Math.Max(-1f, Math.Min(1f, m)) * 32767 * 0.8f));
            return ms.ToArray();
        }

        static void Nota(float[] buf, int hz, double inicio, double f, double vol, double caida)
        {
            int i0 = (int)(inicio * hz);
            for (int i = i0; i < buf.Length; i++)
            {
                double t = (double)(i - i0) / hz;
                double ataque = Math.Min(1.0, t / 0.004);          // 4 ms, sin chasquido
                double env = ataque * Math.Exp(-caida * t);
                // fundamental + armónico suave = timbre de burbuja/campanita
                double v = Math.Sin(2 * Math.PI * f * t) + 0.25 * Math.Sin(2 * Math.PI * f * 2 * t) * Math.Exp(-30 * t);
                buf[i] += (float)(vol * env * v);
            }
        }
    }

    // --------------------------------------------------------- app de bandeja
    sealed class AppBandeja : ApplicationContext
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        readonly NotifyIcon icono = new NotifyIcon();
        readonly Servidor servidor = new Servidor();
        readonly System.Windows.Forms.Timer reloj = new System.Windows.Forms.Timer { Interval = 30000 };
        readonly Mini mini;
        DateTime diaIcono;
        IntPtr hIcono;
        Aviso avisoAbierto;

        public AppBandeja()
        {
            servidor.Iniciar();
            mini = new Mini(AbrirCalendario);
            var menu = new ContextMenuStrip();
            menu.Items.Add("Abrir calendario", null, (s, e) => AbrirCalendario());
            menu.Items.Add("Próximos eventos", null, (s, e) => MostrarMini());
            menu.Items.Add("Probar aviso", null, (s, e) => ProbarAviso());
            var estadoIphone = new ToolStripMenuItem(Sync.Estado) { Enabled = false };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(estadoIphone);
            menu.Items.Add("Conectar iPhone (iCloud)…", null, (s, e) => new ConectarIphone().Show());
            menu.Items.Add("Sincronizar con iPhone ahora", null, (s, e) => Sync.Pedir());
            menu.Opening += (s, e) => estadoIphone.Text = Sync.Estado;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Abrir carpeta de datos", null, (s, e) => Process.Start("explorer.exe", "\"" + Rutas.Datos + "\""));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Salir", null, (s, e) => Salir());
            icono.ContextMenuStrip = menu;
            icono.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) MostrarMini(); };
            icono.Visible = true;
            ActualizarIcono();
            Sync.Iniciar();
            reloj.Tick += (s, e) => Tick();
            reloj.Start();
            // Primera comprobación de avisos unos segundos después de arrancar Windows.
            var inicio = new System.Windows.Forms.Timer { Interval = 4000 };
            inicio.Tick += (s, e) => { inicio.Stop(); inicio.Dispose(); Tick(); };
            inicio.Start();
        }

        void Tick()
        {
            if (diaIcono != DateTime.Today) ActualizarIcono();
            ComprobarAvisos();
        }

        void AbrirCalendario()
        {
            try { Process.Start(servidor.Activo ? Rutas.Url : Rutas.Web); }
            catch (Exception ex) { Datos.Log("Abrir: " + ex.Message); }
        }

        void MostrarMini()
        {
            if (mini.Visible) { mini.Hide(); return; }
            mini.Mostrar(Datos.Cargar());
        }

        // Icono = hoja de calendario con el número del día; se redibuja al cambiar de día.
        void ActualizarIcono()
        {
            diaIcono = DateTime.Today;
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var fondo = new SolidBrush(Estilo.Panel)) g.FillRectangle(fondo, 1, 2, 30, 29);
                using (var b = new SolidBrush(Estilo.Rojo)) g.FillRectangle(b, 1, 2, 30, 8);
                using (var b = new SolidBrush(Estilo.Cian)) g.FillRectangle(b, 1, 2, 10, 3);
                using (var borde = new Pen(Estilo.Rojo)) g.DrawRectangle(borde, 1, 2, 29, 28);
                using (var f = new Font("Consolas", diaIcono.Day > 9 ? 16f : 18f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var b = new SolidBrush(Estilo.Cian))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(diaIcono.Day.ToString(), f, b, new RectangleF(0, 10, 32, 21), sf);
                }
                var nuevo = bmp.GetHicon();
                icono.Icon = Icon.FromHandle(nuevo);
                if (hIcono != IntPtr.Zero) DestroyIcon(hIcono);
                hIcono = nuevo;
            }
            var evs = Datos.Cargar();
            var prox = evs.FirstOrDefault(e => e.Fecha >= DateTime.Today);
            var texto = "Mi calendario · " + DateTime.Today.ToString("ddd d MMM", Estilo.Es) +
                        (prox != null ? "\nPróximo: " + prox.Fecha.ToString("d MMM", Estilo.Es) + " · " + prox.Titulo : "");
            icono.Text = texto.Length > 63 ? texto.Substring(0, 62) + "…" : texto;
        }

        static GraphicsPath Redondo(Rectangle r, int radio)
        {
            var p = new GraphicsPath();
            int d = radio * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Un aviso por día y tipo: "mañana" (el día antes) y "hoy" (el mismo día).
        void ComprobarAvisos()
        {
            var hechos = LeerAvisos();
            var evs = Datos.Cargar();
            var hoy = DateTime.Today;
            var cambios = false;
            foreach (var tipo in new[] { "manana", "hoy" })
            {
                var dia = tipo == "manana" ? hoy.AddDays(1) : hoy;
                var clave = dia.ToString("yyyy-MM-dd") + "|" + tipo;
                if (hechos.Contains(clave)) continue;
                var lista = evs.Where(e => e.Fecha == dia).ToList();
                if (lista.Count == 0) continue;
                var titulo = (tipo == "manana" ? "Mañana, " : "Hoy, ") + dia.ToString("dddd d 'de' MMMM", Estilo.Es) + ": " +
                             lista.Count + (lista.Count == 1 ? " cosa" : " cosas");
                Mostrar(titulo, lista);
                hechos.Add(clave);
                cambios = true;
                break; // si hay dos, el segundo sale en la siguiente comprobación
            }
            if (cambios) GuardarAvisos(hechos);
        }

        void Mostrar(string titulo, IList<Evento> lista)
        {
            try
            {
                if (avisoAbierto != null && !avisoAbierto.IsDisposed) avisoAbierto.Close();
                avisoAbierto = new Aviso(titulo, lista, AbrirCalendario);
                avisoAbierto.Show();
                Sonido.Pop();
                Datos.Log("Aviso mostrado: " + titulo + " en " + avisoAbierto.Bounds + " visible=" + avisoAbierto.Visible);
            }
            catch (Exception ex) { Datos.Log("Aviso fallido: " + ex); }
        }

        public void MiniAlArrancar()
        {
            var t = new System.Windows.Forms.Timer { Interval = 1500 };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); MostrarMini(); };
            t.Start();
        }

        public void ProbarAvisoAlArrancar()
        {
            var t = new System.Windows.Forms.Timer { Interval = 1500 };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); ProbarAviso(); };
            t.Start();
        }

        void ProbarAviso()
        {
            var evs = Datos.Cargar().Where(e => e.Fecha >= DateTime.Today).ToList();
            var prox = evs.FirstOrDefault();
            if (prox == null) { Mostrar("Prueba: no hay nada pendiente", new List<Evento>()); return; }
            Mostrar("Prueba · próximo: " + prox.Fecha.ToString("dddd d 'de' MMMM", Estilo.Es), evs.Where(e => e.Fecha == prox.Fecha).ToList());
        }

        static HashSet<string> LeerAvisos()
        {
            try
            {
                if (File.Exists(Rutas.Avisos))
                    return new HashSet<string>(new JavaScriptSerializer().Deserialize<List<string>>(File.ReadAllText(Rutas.Avisos)) ?? new List<string>());
            }
            catch { }
            return new HashSet<string>();
        }

        static void GuardarAvisos(HashSet<string> h)
        {
            try
            {
                Directory.CreateDirectory(Rutas.Datos);
                var corte = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd");
                var vivos = h.Where(k => string.CompareOrdinal(k, corte) >= 0).OrderBy(k => k).ToList();
                File.WriteAllText(Rutas.Avisos, new JavaScriptSerializer().Serialize(vivos));
            }
            catch (Exception ex) { Datos.Log("avisos.json: " + ex.Message); }
        }

        void Salir()
        {
            reloj.Stop();
            icono.Visible = false;
            servidor.Parar();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { icono.Dispose(); reloj.Dispose(); if (hIcono != IntPtr.Zero) DestroyIcon(hIcono); }
            base.Dispose(disposing);
        }
    }

    static class Programa
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Contains("--configurar-iphone"))
            {
                // Ventana suelta (la app de la bandeja recoge la credencial en su siguiente ronda).
                Application.EnableVisualStyles();
                Application.Run(new ConectarIphone());
                return;
            }
            bool nuevo;
            using (var m = new Mutex(true, @"Local\MiCalendario.Bandeja", out nuevo))
            {
                if (!nuevo)
                {
                    // Ya está en marcha: abre el calendario en vez de duplicar el icono.
                    try { Process.Start(Rutas.Url); } catch { }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Datos.Log("Error: " + e.Exception);
                var app = new AppBandeja();
                if (args.Contains("--probar")) app.ProbarAvisoAlArrancar();
                if (args.Contains("--mini")) app.MiniAlArrancar();
                if (args.Contains("--abrir")) try { Process.Start(Rutas.Url); } catch { }
                Application.Run(app);
            }
        }
    }
}
