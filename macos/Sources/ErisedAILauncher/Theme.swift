import AppKit
import SwiftUI

enum Palette {
    static let canvas = Color(red: 16 / 255, green: 17 / 255, blue: 20 / 255)
    static let surface = Color(red: 24 / 255, green: 26 / 255, blue: 32 / 255)
    static let ink = Color(red: 247 / 255, green: 247 / 255, blue: 244 / 255)
    static let muted = Color(red: 197 / 255, green: 202 / 255, blue: 216 / 255)
    static let border = Color(red: 42 / 255, green: 46 / 255, blue: 56 / 255)
    static let accent = Color(red: 142 / 255, green: 166 / 255, blue: 185 / 255)
    static let primary = Color(red: 232 / 255, green: 235 / 255, blue: 239 / 255)
    static let primaryText = Color(red: 18 / 255, green: 20 / 255, blue: 26 / 255)
    static let error = Color(red: 253 / 255, green: 162 / 255, blue: 155 / 255)
    static let errorSoft = Color(red: 57 / 255, green: 27 / 255, blue: 27 / 255)
    static let warning = Color(red: 241 / 255, green: 207 / 255, blue: 120 / 255)
    static let warningSoft = Color(red: 48 / 255, green: 40 / 255, blue: 22 / 255)
    static let success = Color(red: 155 / 255, green: 199 / 255, blue: 189 / 255)
}

enum AssetImage {
    static func named(_ name: String) -> NSImage? {
        if let image = Bundle.main.image(forResource: name) {
            return image
        }
        if let url = Bundle.main.url(forResource: name, withExtension: "png") {
            return NSImage(contentsOf: url)
        }
        let relative = URL(fileURLWithPath: "Sources/ErisedAILauncher/Resources/\(name).png")
        if FileManager.default.fileExists(atPath: relative.path) {
            return NSImage(contentsOf: relative)
        }
        return nil
    }
}

struct BrandMark: View {
    var body: some View {
        Group {
            if let image = AssetImage.named("erisedai-frontend-logo") {
                Image(nsImage: image)
                    .resizable()
                    .interpolation(.high)
            } else {
                RoundedRectangle(cornerRadius: 16, style: .continuous)
                    .fill(Palette.accent.opacity(0.2))
                    .overlay(
                        Text("E")
                            .font(.system(size: 22, weight: .bold, design: .rounded))
                            .foregroundStyle(Palette.accent)
                    )
            }
        }
        .frame(width: 52, height: 52)
        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
    }
}

struct AccentButton: View {
    let title: String
    var enabled: Bool = true
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Text(title)
                .font(.system(size: 15, weight: .semibold))
                .frame(maxWidth: .infinity)
                .padding(.vertical, 14)
                .foregroundStyle(Palette.primaryText)
                .background(enabled ? Palette.primary : Palette.primary.opacity(0.4))
                .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
        }
        .buttonStyle(.plain)
        .disabled(!enabled)
        .accessibilityLabel(title)
    }
}

struct OutlineButton: View {
    let title: String
    var destructive: Bool = false
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Text(title)
                .font(.system(size: 13, weight: .semibold))
                .padding(.horizontal, 16)
                .padding(.vertical, 12)
                .foregroundStyle(destructive ? Palette.error : Palette.ink)
                .overlay(
                    RoundedRectangle(cornerRadius: 12, style: .continuous)
                        .stroke(destructive ? Palette.error.opacity(0.4) : Palette.border, lineWidth: 1)
                )
        }
        .buttonStyle(.plain)
        .accessibilityLabel(title)
    }
}

struct FieldCard<Content: View>: View {
    let content: Content
    init(@ViewBuilder content: () -> Content) {
        self.content = content()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            content
        }
        .padding(22)
        .background(Palette.surface)
        .overlay(
            RoundedRectangle(cornerRadius: 20, style: .continuous)
                .stroke(Palette.border, lineWidth: 1)
        )
        .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
    }
}

struct LabeledField: View {
    let title: String
    @Binding var text: String
    var placeholder: String
    var secret: Bool = false
    @State private var reveal = false
    @ObservedObject private var l10n = L10n.shared

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(title)
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(Palette.ink)
            HStack {
                Group {
                    if secret && !reveal {
                        SecureField("", text: $text, prompt: Text(placeholder).foregroundColor(Palette.muted.opacity(0.7)))
                    } else {
                        TextField("", text: $text, prompt: Text(placeholder).foregroundColor(Palette.muted.opacity(0.7)))
                    }
                }
                .textFieldStyle(.plain)
                .font(.system(size: 14, design: .monospaced))
                .foregroundStyle(Palette.ink)
                if secret {
                    Button(reveal ? l10n.t("reveal.hide") : l10n.t("reveal.show")) { reveal.toggle() }
                        .buttonStyle(.plain)
                        .font(.system(size: 12, weight: .medium))
                        .foregroundStyle(Palette.accent)
                }
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 12)
            .background(Palette.canvas)
            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .stroke(Palette.border, lineWidth: 1)
            )
        }
    }
}
