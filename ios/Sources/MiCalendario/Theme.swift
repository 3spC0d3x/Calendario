import SwiftUI
import EventKit

// Colores del tema GHOST//IDE (los mismos que la app del PC).
enum Ghost {
    static let fondo = Color(red: 0.012, green: 0.020, blue: 0.035)
    static let panel = Color(red: 0.039, green: 0.047, blue: 0.071)
    static let linea = Color(red: 0.106, green: 0.114, blue: 0.157)
    static let tinta = Color(red: 0.902, green: 0.910, blue: 0.933)
    static let gris = Color(red: 0.490, green: 0.510, blue: 0.580)
    static let cian = Color(red: 0.333, green: 0.965, blue: 1.0)
    static let rojo = Color(red: 1.0, green: 0.251, blue: 0.361)
    static let amarillo = Color(red: 0.961, green: 0.902, blue: 0.259)
    static let verde = Color(red: 0.239, green: 1.0, blue: 0.545)
    static let rosa = Color(red: 1.0, green: 0.490, blue: 0.565)

    static func mono(_ size: CGFloat, _ weight: Font.Weight = .regular) -> Font {
        .system(size: size, weight: weight, design: .monospaced)
    }

    // Mismo criterio de color que el PC: BD verde, LM cian, Estudio amarillo, resto rosa.
    static func color(for e: EKEvent) -> Color {
        let t = e.title ?? ""
        if t.hasPrefix("BD ·") { return verde }
        if t.hasPrefix("LM ·") { return cian }
        if t.hasPrefix("Estudio") { return amarillo }
        return rosa
    }
}

extension Calendar {
    static let es: Calendar = {
        var c = Calendar(identifier: .gregorian)
        c.locale = Locale(identifier: "es_ES")
        c.firstWeekday = 2
        return c
    }()
}

extension DateFormatter {
    static func es(_ format: String) -> DateFormatter {
        let f = DateFormatter()
        f.locale = Locale(identifier: "es_ES")
        f.dateFormat = format
        return f
    }
}
