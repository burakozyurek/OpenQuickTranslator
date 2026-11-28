import Cocoa
import CoreGraphics

/// Global keyboard monitor that triggers ONLY when the user presses the C key twice
/// while holding Command (⌘) or Control (⌃).
/// Uses CGEventTap when permitted, and falls back to NSEvent global+local monitors
/// so Accessibility permission alone is sufficient on newer macOS versions.
final class KeyboardMonitor {
    private static let keyCodeC: UInt16 = 8 // kVK_ANSI_C
    private static let doublePressTimeout: TimeInterval = 0.7

    var onDoubleCopyPressed: (() -> Void)?

    private var eventTap: CFMachPort?
    private var runLoopSource: CFRunLoopSource?
    private var globalMonitor: Any?
    private var localMonitor: Any?

    private var isCDown = false
    private var cPressCount = 0
    private var lastCPressTime: TimeInterval = 0

    static func ensureAccessibilityPermission(prompt: Bool) -> Bool {
        let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
        let options = [key: prompt] as CFDictionary
        return AXIsProcessTrustedWithOptions(options)
    }

    @discardableResult
    func start() -> Bool {
        if eventTap != nil || globalMonitor != nil {
            return true
        }

        if startEventTap() {
            return true
        }

        // Fallback: NSEvent global + local monitor works with Accessibility permission
        // even when CGEventTap (.listenOnly) is blocked by Input Monitoring TCC.
        if Self.ensureAccessibilityPermission(prompt: false) {
            return startNSEventMonitors()
        }

        return false
    }

    private func startEventTap() -> Bool {
        let mask: CGEventMask =
            (1 << CGEventType.keyDown.rawValue) |
            (1 << CGEventType.keyUp.rawValue) |
            (1 << CGEventType.flagsChanged.rawValue)

        let userInfo = Unmanaged.passUnretained(self).toOpaque()

        guard let tap = CGEvent.tapCreate(
            tap: .cgSessionEventTap,
            place: .headInsertEventTap,
            options: .listenOnly,
            eventsOfInterest: mask,
            callback: { _, type, event, userInfo -> Unmanaged<CGEvent>? in
                guard let userInfo = userInfo else {
                    return Unmanaged.passUnretained(event)
                }
                let monitor = Unmanaged<KeyboardMonitor>.fromOpaque(userInfo).takeUnretainedValue()
                monitor.handleCGEvent(type: type, event: event)
                return Unmanaged.passUnretained(event)
            },
            userInfo: userInfo
        ) else {
            return false
        }

        let source = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, tap, 0)
        CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes)
        CGEvent.tapEnable(tap: tap, enable: true)

        self.eventTap = tap
        self.runLoopSource = source
        return true
    }

    private func startNSEventMonitors() -> Bool {
        let mask: NSEvent.EventTypeMask = [.keyDown, .keyUp, .flagsChanged]

        globalMonitor = NSEvent.addGlobalMonitorForEvents(matching: mask) { [weak self] event in
            self?.handleNSEvent(event)
        }

        localMonitor = NSEvent.addLocalMonitorForEvents(matching: mask) { [weak self] event in
            self?.handleNSEvent(event)
            return event
        }

        return globalMonitor != nil
    }

    func stop() {
        if let source = runLoopSource {
            CFRunLoopRemoveSource(CFRunLoopGetMain(), source, .commonModes)
            runLoopSource = nil
        }
        if let tap = eventTap {
            CGEvent.tapEnable(tap: tap, enable: false)
            CFMachPortInvalidate(tap)
            eventTap = nil
        }
        if let gm = globalMonitor {
            NSEvent.removeMonitor(gm)
            globalMonitor = nil
        }
        if let lm = localMonitor {
            NSEvent.removeMonitor(lm)
            localMonitor = nil
        }
    }

    private func handleCGEvent(type: CGEventType, event: CGEvent) {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            if let tap = eventTap {
                CGEvent.tapEnable(tap: tap, enable: true)
            }
            return
        }

        let flags = event.flags
        let isModifierHeld = flags.contains(.maskCommand) || flags.contains(.maskControl)

        if type == .flagsChanged {
            if !isModifierHeld {
                cPressCount = 0
            }
            return
        }

        let keyCode = UInt16(event.getIntegerValueField(.keyboardEventKeycode))
        let isRepeat = event.getIntegerValueField(.keyboardEventAutorepeat) != 0

        processKey(
            isKeyDown: type == .keyDown,
            isKeyUp: type == .keyUp,
            keyCode: keyCode,
            isRepeat: isRepeat,
            isModifierHeld: isModifierHeld
        )
    }

    private func handleNSEvent(_ event: NSEvent) {
        let isModifierHeld = event.modifierFlags.contains(.command) || event.modifierFlags.contains(.control)

        if event.type == .flagsChanged {
            if !isModifierHeld {
                cPressCount = 0
            }
            return
        }

        let isKeyDown = event.type == .keyDown
        let isKeyUp = event.type == .keyUp
        guard isKeyDown || isKeyUp else { return }

        processKey(
            isKeyDown: isKeyDown,
            isKeyUp: isKeyUp,
            keyCode: event.keyCode,
            isRepeat: isKeyDown ? event.isARepeat : false,
            isModifierHeld: isModifierHeld
        )
    }

    private func processKey(isKeyDown: Bool, isKeyUp: Bool, keyCode: UInt16, isRepeat: Bool, isModifierHeld: Bool) {
        if keyCode == Self.keyCodeC {
            if isKeyDown {
                if isRepeat || isCDown { return }
                isCDown = true

                if isModifierHeld {
                    let now = ProcessInfo.processInfo.systemUptime
                    if cPressCount == 1 && (now - lastCPressTime) <= Self.doublePressTimeout {
                        cPressCount = 0
                        lastCPressTime = 0
                        DispatchQueue.main.async { [weak self] in
                            self?.onDoubleCopyPressed?()
                        }
                    } else {
                        cPressCount = 1
                        lastCPressTime = now
                    }
                } else {
                    cPressCount = 0
                }
            } else if isKeyUp {
                isCDown = false
            }
        } else if isKeyDown {
            cPressCount = 0
        }
    }

    deinit {
        stop()
    }
}
