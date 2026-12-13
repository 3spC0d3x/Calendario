import SwiftUI

@main
struct MiCalendarioApp: App {
    @StateObject private var store = CalendarStore()
    @Environment(\.scenePhase) private var phase

    var body: some Scene {
        WindowGroup {
            ContentView()
                .environmentObject(store)
                .preferredColorScheme(.dark)
                .task { await store.start() }
                .onChange(of: phase) { _, nuevo in
                    if nuevo == .active { store.reload() }
                }
        }
    }
}
