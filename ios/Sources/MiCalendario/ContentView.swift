import SwiftUI
import EventKit

struct ContentView: View {
    @EnvironmentObject var store: CalendarStore
    @State private var mes = Calendar.es.date(from: Calendar.es.dateComponents([.year, .month], from: Date()))!
    @State private var elegido: Date? = nil
    @State private var anadiendo = false

    var body: some View {
        NavigationStack {
            ZStack {
                Ghost.fondo.ignoresSafeArea()
                switch store.estado {
                case .cargando: ProgressView().tint(Ghost.cian)
                case .sinPermiso:
                    Aviso(texto: "Sin permiso para el calendario.\nAjustes › Calendario (esta app) › Acceso total.")
                case .sinCalendario:
                    Aviso(texto: "No encuentro \"\(CalendarStore.nombre)\".\nConecta primero el PC (CONECTAR-IPHONE.cmd) y espera un par de minutos.")
                case .listo: principal
                }
            }
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    Text("■ GHOST//CALENDARIO").font(Ghost.mono(13, .bold)).foregroundStyle(Ghost.rojo)
                }
                ToolbarItem(placement: .topBarTrailing) {
                    Button { anadiendo = true } label: { Image(systemName: "plus") }
                        .tint(Ghost.amarillo)
                        .disabled(store.estado != .listo)
                }
            }
            .toolbarBackground(Ghost.panel, for: .navigationBar)
            .toolbarBackground(.visible, for: .navigationBar)
            .sheet(isPresented: $anadiendo) {
                AnadirView(diaInicial: elegido ?? Date()).environmentObject(store)
            }
            .refreshable { store.reload() }
        }
    }

    private var principal: some View {
        List {
            Section { MesView(mes: $mes, elegido: $elegido) }
                .listRowBackground(Ghost.panel)
            let dias = agrupados()
            if dias.isEmpty {
                Text("Nada pendiente").font(Ghost.mono(13)).foregroundStyle(Ghost.gris).listRowBackground(Ghost.panel)
            }
            ForEach(dias, id: \.0) { dia, lista in
                Section {
                    ForEach(lista, id: \.calendarItemIdentifier) { e in
                        FilaEvento(e: e)
                            .swipeActions { Button("Borrar", role: .destructive) { store.borrar(e) } }
                    }
                    .listRowBackground(Ghost.panel)
                } header: {
                    Text(DateFormatter.es("EEEE d 'de' MMMM").string(from: dia).uppercased())
                        .font(Ghost.mono(11, .bold))
                        .foregroundStyle(Calendar.es.isDateInToday(dia) ? Ghost.amarillo : Ghost.cian)
                }
            }
        }
        .scrollContentBackground(.hidden)
        .listStyle(.insetGrouped)
    }

    private func agrupados() -> [(Date, [EKEvent])] {
        let base = elegido.map { store.eventos(en: $0) } ?? store.proximos()
        let g = Dictionary(grouping: base) { Calendar.es.startOfDay(for: $0.startDate) }
        return g.keys.sorted().map { ($0, g[$0]!) }
    }
}

struct FilaEvento: View {
    let e: EKEvent
    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            Rectangle().fill(Ghost.color(for: e)).frame(width: 3)
            VStack(alignment: .leading, spacing: 3) {
                Text(e.title ?? "(sin título)").font(Ghost.mono(14, .semibold)).foregroundStyle(Ghost.tinta)
                Text(e.isAllDay ? "Todo el día" : DateFormatter.es("HH:mm").string(from: e.startDate))
                    .font(Ghost.mono(11)).foregroundStyle(Ghost.gris)
                if let n = e.notes, !n.isEmpty {
                    Text(n).font(Ghost.mono(11)).foregroundStyle(Ghost.gris).lineLimit(2)
                }
            }
        }
        .padding(.vertical, 2)
    }
}

struct Aviso: View {
    let texto: String
    var body: some View {
        Text(texto).font(Ghost.mono(14)).foregroundStyle(Ghost.tinta).multilineTextAlignment(.center).padding(30)
    }
}

struct MesView: View {
    @EnvironmentObject var store: CalendarStore
    @Binding var mes: Date
    @Binding var elegido: Date?
    private let cols = Array(repeating: GridItem(.flexible(), spacing: 2), count: 7)

    var body: some View {
        VStack(spacing: 8) {
            HStack {
                Button { cambiar(-1) } label: { Image(systemName: "chevron.left") }.buttonStyle(.borderless)
                Spacer()
                Button {
                    mes = Calendar.es.date(from: Calendar.es.dateComponents([.year, .month], from: Date()))!
                    elegido = nil
                } label: {
                    Text(DateFormatter.es("LLLL yyyy").string(from: mes).uppercased()).font(Ghost.mono(15, .bold)).foregroundStyle(Ghost.tinta)
                }.buttonStyle(.borderless)
                Spacer()
                Button { cambiar(1) } label: { Image(systemName: "chevron.right") }.buttonStyle(.borderless)
            }
            .tint(Ghost.cian)
            LazyVGrid(columns: cols, spacing: 2) {
                ForEach(["L", "M", "X", "J", "V", "S", "D"], id: \.self) {
                    Text($0).font(Ghost.mono(10, .bold)).foregroundStyle(Ghost.gris)
                }
                ForEach(Array(celdas().enumerated()), id: \.offset) { _, dia in
                    if let dia { celda(dia) } else { Color.clear.frame(height: 38) }
                }
            }
        }
        .padding(.vertical, 6)
    }

    private func celda(_ dia: Date) -> some View {
        let evs = store.eventos(en: dia)
        let hoy = Calendar.es.isDateInToday(dia)
        let sel = elegido.map { Calendar.es.isDate($0, inSameDayAs: dia) } ?? false
        return Button {
            elegido = sel ? nil : dia
        } label: {
            VStack(spacing: 2) {
                Text("\(Calendar.es.component(.day, from: dia))")
                    .font(Ghost.mono(13, hoy ? .bold : .regular))
                    .foregroundStyle(hoy ? Ghost.amarillo : Ghost.tinta)
                HStack(spacing: 2) {
                    ForEach(Array(evs.prefix(3).enumerated()), id: \.offset) { _, e in
                        Circle().fill(Ghost.color(for: e)).frame(width: 4, height: 4)
                    }
                }.frame(height: 4)
            }
            .frame(maxWidth: .infinity, minHeight: 38)
            .background(sel ? Ghost.linea : Color.clear)
            .overlay(Rectangle().stroke(sel ? Ghost.cian : Color.clear, lineWidth: 1))
        }
        .buttonStyle(.plain)
    }

    private func cambiar(_ n: Int) {
        mes = Calendar.es.date(byAdding: .month, value: n, to: mes)!
        elegido = nil
    }

    private func celdas() -> [Date?] {
        let c = Calendar.es
        let dias = c.range(of: .day, in: .month, for: mes)!.count
        let primero = (c.component(.weekday, from: mes) + 5) % 7 // lunes = 0
        return Array(repeating: nil, count: primero) + (0..<dias).map { c.date(byAdding: .day, value: $0, to: mes) }
    }
}
