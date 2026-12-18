import Foundation

// Compiled into both targets. The extension only sees display names and the voice switch.
public enum ModelProvider: String, Codable, CaseIterable, Sendable {
    case claude, chatgpt, local, api

    public var name: String {
        switch self {
        case .claude: "Claude"
        case .chatgpt: "ChatGPT"
        case .local: "Local"
        case .api: "API key"
        }
    }
}

public struct VoiceWidgetState: Codable, Equatable, Sendable {
    public static let kind = "OsmoDiveVoice"
    private static let domain = "local.skydive-lab.dive.widget-state" as CFString
    private static let key = "controls" as CFString
    public let enabled: Bool
    public let selected: ModelProvider
    public let names: [ModelProvider: String]
    private let revision: UUID

    public init(enabled: Bool, selected: ModelProvider, names: [ModelProvider: String]) {
        self.enabled = enabled
        self.selected = selected
        self.names = names
        self.revision = UUID()
    }

    public enum Action: Equatable {
        case voice(Bool)
        case model(ModelProvider)
    }

    // A URL can also come from a website. Only accept exact actions issued for this timeline.
    public func link(_ action: Action) -> URL {
        let path: String
        switch action {
        case .voice(let value): path = value ? "on" : "off"
        case .model(let provider): path = provider.rawValue
        }
        return URL(string: "osmodive-widget://controls/\(revision.uuidString)/\(path)")!
    }

    public func action(for url: URL) -> Action? {
        let allowed: [Action] = [.voice(!enabled)] + ModelProvider.allCases.map(Action.model)
        return allowed.first { link($0).absoluteString == url.absoluteString }
    }

    public static func load() -> Self? {
        CFPreferencesAppSynchronize(domain)
        guard let data = CFPreferencesCopyAppValue(key, domain) as? Data else { return nil }
        return try? JSONDecoder().decode(Self.self, from: data)
    }

    #if !WIDGET_EXTENSION
    public func publish() {
        guard let data = try? JSONEncoder().encode(self) else { return }
        CFPreferencesSetAppValue(Self.key, data as CFData, Self.domain)
        CFPreferencesAppSynchronize(Self.domain)
    }
    #endif
}
