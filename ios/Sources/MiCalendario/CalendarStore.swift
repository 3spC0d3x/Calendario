import Foundation
import EventKit
import UserNotifications

// Lee y escribe en el calendario "Mi calendario" de iCloud, el mismo que sincroniza la app del PC.
// Los avisos de cada evento los da el Calendario de iOS (alarmas del evento); además esta app
// programa un resumen la víspera a las 21:00, como el aviso "Mañana" del PC.
@MainActor
final class CalendarStore: ObservableObject {
    static let nombre = "Mi calendario"

    enum Estado: Equatable { case cargando, sinPermiso, sinCalendario, listo }

    @Published var estado: Estado = .cargando
    @Published var eventos: [EKEvent] = []

    let store = EKEventStore()
    private var calendario: EKCalendar?
    private var observador: NSObjectProtocol?

    func start() async {
        do {
            let ok = try await store.requestFullAccessToEvents()
            guard ok else { estado = .sinPermiso; return }
        } catch {
            estado = .sinPermiso; return
        }
        _ = try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound, .badge])
        observador = NotificationCenter.default.addObserver(forName: .EKEventStoreChanged, object: store, queue: .main) { [weak self] _ in
            Task { @MainActor in self?.reload() }
        }
        reload()
    }

    func reload() {
        guard EKEventStore.authorizationStatus(for: .event) == .fullAccess else { return }
        store.refreshSourcesIfNecessary()
        calendario = store.calendars(for: .event).first { $0.title == Self.nombre }
        guard let cal = calendario else { estado = .sinCalendario; eventos = []; return }
        let hoy = Calendar.es.startOfDay(for: Date())
        let desde = Calendar.es.date(byAdding: .day, value: -62, to: hoy)!
        let hasta = Calendar.es.date(byAdding: .day, value: 400, to: hoy)!
        let pred = store.predicateForEvents(withStart: desde, end: hasta, calendars: [cal])
        eventos = store.events(matching: pred).sorted { $0.startDate < $1.startDate }
        estado = .listo
        programarResumenes()
    }

    func eventos(en dia: Date) -> [EKEvent] {
        eventos.filter { Calendar.es.isDate($0.startDate, inSameDayAs: dia) }
    }

    func proximos(_ n: Int = 40) -> [EKEvent] {
        let hoy = Calendar.es.startOfDay(for: Date())
        return Array(eventos.filter { $0.endDate >= hoy }.prefix(n))
    }

    @discardableResult
    func anadir(titulo: String, dia: Date, hora: Date?, notas: String) -> String? {
        guard let cal = calendario else { return "No encuentro el calendario \(Self.nombre)." }
        let e = EKEvent(eventStore: store)
        e.calendar = cal
        e.title = titulo
        e.notes = notas.isEmpty ? nil : notas
        if let hora {
            let c = Calendar.es.dateComponents([.hour, .minute], from: hora)
            let ini = Calendar.es.date(bySettingHour: c.hour ?? 9, minute: c.minute ?? 0, second: 0, of: dia)!
            e.startDate = ini
            e.endDate = ini.addingTimeInterval(3600)
            e.addAlarm(EKAlarm(relativeOffset: -30 * 60))
        } else {
            let ini = Calendar.es.startOfDay(for: dia)
            e.isAllDay = true
            e.startDate = ini
            e.endDate = Calendar.es.date(byAdding: .day, value: 1, to: ini)!
            e.addAlarm(EKAlarm(relativeOffset: -15 * 3600)) // 9:00 del día antes
            e.addAlarm(EKAlarm(relativeOffset: 9 * 3600))   // 9:00 del mismo día
        }
        do { try store.save(e, span: .thisEvent, commit: true) } catch { return error.localizedDescription }
        reload()
        return nil
    }

    func borrar(_ e: EKEvent) {
        try? store.remove(e, span: .thisEvent, commit: true)
        reload()
    }

    // Resumen la víspera a las 21:00 para los próximos 14 días.
    private func programarResumenes() {
        let centro = UNUserNotificationCenter.current()
        centro.removePendingNotificationRequests(withIdentifiers: (0..<15).map { "resumen-\($0)" })
        let hoy = Calendar.es.startOfDay(for: Date())
        let f = DateFormatter.es("EEEE d 'de' MMMM")
        for i in 1...14 {
            guard let dia = Calendar.es.date(byAdding: .day, value: i, to: hoy),
                  let aviso = Calendar.es.date(byAdding: .hour, value: -3, to: dia), aviso > Date() else { continue }
            let lista = eventos(en: dia)
            if lista.isEmpty { continue }
            let c = UNMutableNotificationContent()
            c.title = "Mañana, \(f.string(from: dia)): \(lista.count) \(lista.count == 1 ? "cosa" : "cosas")"
            c.body = lista.prefix(5).map { "› " + ($0.title ?? "") }.joined(separator: "\n")
            c.sound = .default
            let comp = Calendar.es.dateComponents([.year, .month, .day, .hour, .minute], from: aviso)
            centro.add(UNNotificationRequest(identifier: "resumen-\(i)", content: c,
                                             trigger: UNCalendarNotificationTrigger(dateMatching: comp, repeats: false)))
        }
    }
}
