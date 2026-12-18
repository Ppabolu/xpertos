import SwiftUI
import WidgetKit

struct VoiceEntry: TimelineEntry {
    let date = Date()
    let state: VoiceWidgetState?
}

struct VoiceTimeline: TimelineProvider {
    func placeholder(in context: Context) -> VoiceEntry {
        VoiceEntry(state: VoiceWidgetState(enabled: true, selected: .claude,
                                          names: [.claude: "Sonnet + Opus", .chatgpt: "Codex default"]))
    }

    func getSnapshot(in context: Context, completion: @escaping (VoiceEntry) -> Void) {
        if context.isPreview { completion(placeholder(in: context)) }
        else { completion(VoiceEntry(state: VoiceWidgetState.load())) }
    }

    func getTimeline(in context: Context, completion: @escaping (Timeline<VoiceEntry>) -> Void) {
        let entry = VoiceEntry(state: VoiceWidgetState.load())
        completion(Timeline(entries: [entry], policy: .after(Date().addingTimeInterval(900))))
    }
}

struct VoiceControls: View {
    let state: VoiceWidgetState
    @Environment(\.colorScheme) private var scheme
    private let teal = Color(red: 0.07, green: 0.47, blue: 0.44)
    private var accent: Color { scheme == .dark ? Color.mint : teal }

    var body: some View {
        VStack(spacing: 9) {
            HStack(spacing: 8) {
                Image(systemName: "waveform").font(.title2.bold()).foregroundStyle(accent)
                VStack(alignment: .leading, spacing: 1) {
                    Text("OsmoDive").font(.headline)
                    Text("Voice input").font(.caption).foregroundStyle(.secondary)
                }
                Spacer()
                Link(destination: state.link(.voice(!state.enabled))) {
                    Label(state.enabled ? "On" : "Off", systemImage: "power")
                        .font(.system(size: 13, weight: .semibold))
                        .frame(width: 72, height: 30)
                        .foregroundStyle(state.enabled ? Color.white : .primary)
                        .background(state.enabled ? teal : Color.primary.opacity(0.09), in: Capsule())
                }
                .accessibilityLabel(state.enabled ? "Turn off all voice input" : "Enable right Option voice input")
            }
            VStack(spacing: 5) {
                HStack(spacing: 5) { option(.claude); option(.chatgpt) }
                HStack(spacing: 5) { option(.local); option(.api) }
            }
        }
    }

    private func option(_ kind: ModelProvider) -> some View {
        let selected = kind == state.selected
        let model = state.names[kind] ?? "Set up…"
        return Link(destination: state.link(.model(kind))) {
            HStack(spacing: 4) {
                VStack(alignment: .leading, spacing: 0) {
                    Text(kind.name).font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.primary)
                    Text(model).font(.system(size: 10)).foregroundStyle(Color.primary.opacity(0.72)).truncationMode(.middle)
                }.lineLimit(1)
                Spacer(minLength: 0)
                if selected { Image(systemName: "checkmark.circle.fill").foregroundStyle(accent) }
            }
            .padding(.horizontal, 9)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .background(selected ? accent.opacity(0.15) : Color.primary.opacity(0.055), in: RoundedRectangle(cornerRadius: 10))
        }
        .accessibilityLabel("\(kind.name), \(model)\(selected ? ", selected" : "")")
    }
}

@main
struct VoiceWidget: Widget {
    var body: some WidgetConfiguration {
        StaticConfiguration(kind: VoiceWidgetState.kind, provider: VoiceTimeline()) { entry in
            Group {
                if let state = entry.state { VoiceControls(state: state) }
                else { Label("Open OsmoDive to set up voice controls", systemImage: "waveform") }
            }
            .containerBackground(for: .widget) {
                LinearGradient(colors: [Color.teal.opacity(0.13), Color.clear], startPoint: .topLeading, endPoint: .bottomTrailing)
            }
        }
        .configurationDisplayName("Voice & AI model")
        .description("Turn voice input on or off and switch between your saved AI models.")
        .supportedFamilies([.systemMedium])
    }
}
