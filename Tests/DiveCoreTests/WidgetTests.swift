import Foundation
import Testing
@testable import DiveCore

@Test func widgetLinksOnlyApplyToTheirOwnState() throws {
    let state = VoiceWidgetState(enabled: true, selected: .claude, names: [:])
    let restored = try JSONDecoder().decode(VoiceWidgetState.self, from: JSONEncoder().encode(state))
    #expect(restored.action(for: state.link(.voice(false))) == .voice(false))
    #expect(restored.action(for: state.link(.voice(true))) == nil)
    for provider in ModelProvider.allCases {
        #expect(restored.action(for: state.link(.model(provider))) == .model(provider))
    }
    let stale = VoiceWidgetState(enabled: true, selected: .claude, names: [:])
    #expect(restored.action(for: stale.link(.model(.api))) == nil)
    let modified = try #require(URL(string: state.link(.model(.local)).absoluteString + "?address=other"))
    #expect(restored.action(for: modified) == nil)
    let off = VoiceWidgetState(enabled: false, selected: .chatgpt, names: [:])
    #expect(off.action(for: off.link(.voice(true))) == .voice(true))
}

@Test func handsFreeLinksOnlyChangeTheCurrentListeningMode() throws {
    let idle = VoiceWidgetState(enabled: true, selected: .claude, names: [:])
    let start = idle.link(.handsFree(true))
    #expect(idle.action(for: start) == .handsFree(true))
    #expect(idle.action(for: idle.link(.handsFree(false))) == nil)

    let active = VoiceWidgetState(enabled: true, handsFree: true, selected: .claude, names: [:])
    let restored = try JSONDecoder().decode(VoiceWidgetState.self, from: JSONEncoder().encode(active))
    #expect(restored.handsFree)
    #expect(restored.action(for: active.link(.handsFree(false))) == .handsFree(false))
    #expect(restored.action(for: active.link(.voice(false))) == .voice(false))
    #expect(restored.action(for: active.link(.handsFree(true))) == nil)
    #expect(restored.action(for: start) == nil)
    let stopped = VoiceWidgetState(enabled: true, selected: .claude, names: [:])
    #expect(stopped.action(for: start) == nil)
}

@Test func handsFreeIsSessionOnlyAndRequiresVoicePower() throws {
    let domain = "widget-tests." + UUID().uuidString
    let defaults = try #require(UserDefaults(suiteName: domain))
    defer { defaults.removePersistentDomain(forName: domain) }
    let prefs = ModelPreferences(defaults)
    #expect(prefs.widgetState(handsFree: true).handsFree)
    #expect(!ModelPreferences(defaults).widgetState().handsFree)
    prefs.setVoiceEnabled(false)
    let off = prefs.widgetState(handsFree: true)
    #expect(!off.handsFree)
    #expect(off.action(for: off.link(.handsFree(true))) == nil)
    #expect(off.action(for: off.link(.voice(true))) == .voice(true))
    prefs.setVoiceEnabled(true)
    #expect(!prefs.widgetState().handsFree)
}

@Test func voicePowerPersistsIndependentlyOfModel() throws {
    let domain = "widget-tests." + UUID().uuidString
    let defaults = try #require(UserDefaults(suiteName: domain))
    defer { defaults.removePersistentDomain(forName: domain) }
    let prefs = ModelPreferences(defaults)
    #expect(prefs.voiceEnabled)
    #expect(prefs.active == ModelChoice(.claude))
    #expect(prefs.choice(for: .local) == nil)
    #expect(prefs.choice(for: .api) == nil)
    #expect(prefs.draft(for: .local).address == "http://localhost:11434/v1")
    prefs.setVoiceEnabled(false)
    prefs.save(ModelChoice(.chatgpt, model: "custom-model"))
    let state = ModelPreferences(defaults).widgetState()
    #expect(!state.enabled)
    #expect(state.selected == .chatgpt)
    #expect(state.names[.chatgpt] == "custom-model")
    #expect(state.names[.api] == nil)
    prefs.setVoiceEnabled(true)
    #expect(prefs.widgetState().enabled)
    #expect(prefs.active.kind == .chatgpt)
}

@Test func widgetRecallsExistingSettingsWithoutExposingServers() throws {
    let domain = "widget-tests." + UUID().uuidString
    let defaults = try #require(UserDefaults(suiteName: domain))
    defer { defaults.removePersistentDomain(forName: domain) }
    let original = ModelChoice(.api, address: "https://private.example/v1", model: "fast", strong: "strong")
    defaults.set(try JSONEncoder().encode(original), forKey: "ai")
    let prefs = ModelPreferences(defaults)
    #expect(prefs.active == original)
    let local = ModelChoice(.local, address: "http://localhost:1234/v1", model: "local-1")
    prefs.save(local)
    prefs.save(ModelChoice(.chatgpt))
    #expect(prefs.choice(for: .api) == original)
    #expect(prefs.choice(for: .local) == local)
    let state = prefs.widgetState()
    #expect(state.names[.api] == "fast")
    #expect(state.names[.local] == "local-1")
    let data = try JSONEncoder().encode(state)
    #expect(!String(decoding: data, as: UTF8.self).contains("private.example"))
}
