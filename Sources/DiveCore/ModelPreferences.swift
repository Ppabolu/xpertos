import Foundation

/// The existing "ai" key remains the active model. Only explicitly applied choices
/// are remembered for quick switching. API keys stay in the app's Keychain.
public struct ModelPreferences {
    private let defaults: UserDefaults

    public init(_ defaults: UserDefaults = .standard) { self.defaults = defaults }

    private func read(_ key: String) -> ModelChoice? {
        defaults.data(forKey: key).flatMap { try? JSONDecoder().decode(ModelChoice.self, from: $0) }
    }

    public var active: ModelChoice { read("ai") ?? ModelChoice(.claude) }
    public var voiceEnabled: Bool { !defaults.bool(forKey: "voiceDisabled") }

    public func setVoiceEnabled(_ enabled: Bool) {
        defaults.set(!enabled, forKey: "voiceDisabled")
    }

    public func save(_ choice: ModelChoice) {
        let previous = active
        defaults.set(try? JSONEncoder().encode(previous), forKey: "ai." + previous.kind.rawValue)
        defaults.set(try? JSONEncoder().encode(choice), forKey: "ai")
    }

    public func choice(for kind: ModelProvider) -> ModelChoice? {
        if active.kind == kind { return active }
        if let saved = read("ai." + kind.rawValue), saved.kind == kind { return saved }
        return kind == .claude || kind == .chatgpt ? ModelChoice(kind) : nil
    }

    public func draft(for kind: ModelProvider) -> ModelChoice {
        choice(for: kind) ?? ModelChoice(kind, address: ModelChoice.presets.first { $0.kind == kind }?.address ?? "")
    }

    public func widgetState(handsFree: Bool = false) -> VoiceWidgetState {
        var names: [ModelProvider: String] = [:]
        for kind in ModelProvider.allCases {
            guard let choice = choice(for: kind) else { continue }
            let model = choice.model.trimmingCharacters(in: .whitespacesAndNewlines)
            names[kind] = kind == .claude ? "Sonnet + Opus" : model.isEmpty ? "Codex default" : String(model.prefix(80))
        }
        return VoiceWidgetState(enabled: voiceEnabled, handsFree: handsFree, selected: active.kind, names: names)
    }
}
