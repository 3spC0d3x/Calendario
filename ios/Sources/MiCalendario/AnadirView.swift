import SwiftUI

struct AnadirView: View {
    @EnvironmentObject var store: CalendarStore
    @Environment(\.dismiss) private var cerrar
    let diaInicial: Date
    @State private var titulo = ""
    @State private var dia = Date()
    @State private var conHora = true
    @State private var hora = Calendar.es.date(bySettingHour: 10, minute: 0, second: 0, of: Date())!
    @State private var notas = ""
    @State private var error: String?

    var body: some View {
        NavigationStack {
            Form {
                Section {
                    TextField("Qué", text: $titulo).font(Ghost.mono(15))
                    DatePicker("Día", selection: $dia, displayedComponents: .date)
                    Toggle("Con hora", isOn: $conHora).tint(Ghost.cian)
                    if conHora { DatePicker("Hora", selection: $hora, displayedComponents: .hourAndMinute) }
                    TextField("Notas", text: $notas, axis: .vertical).lineLimit(1...4)
                } footer: {
                    Text(conHora ? "Aviso 30 min antes." : "Avisos a las 9:00 del día antes y del mismo día.")
                        .font(Ghost.mono(11))
                }
                if let error { Text(error).foregroundStyle(Ghost.rojo) }
            }
            .scrollContentBackground(.hidden)
            .background(Ghost.fondo)
            .environment(\.locale, Locale(identifier: "es_ES"))
            .navigationTitle("Nuevo evento")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Cancelar") { cerrar() } }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Guardar") {
                        let t = titulo.trimmingCharacters(in: .whitespaces)
                        if let e = store.anadir(titulo: t, dia: dia, hora: conHora ? hora : nil, notas: notas) { error = e } else { cerrar() }
                    }
                    .disabled(titulo.trimmingCharacters(in: .whitespaces).isEmpty)
                }
            }
            .tint(Ghost.amarillo)
            .onAppear { dia = diaInicial }
        }
    }
}
