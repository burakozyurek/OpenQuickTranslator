import Cocoa
import CoreGraphics

/// Global keyboard monitor using CGEventTap that triggers ONLY when the user
/// presses the C key twice while holding Command (⌘) — or Control (⌃).
final class KeyboardMonitor {
    private static let keyCodeC: Int64 = 8 // kVK_ANSI_C
    private static let doublePressTimeout: TimeInterval = 0.7

    var onDoubleCopyPressed: (() -> Void)?

    private var eventTap: CFMachPort?
    private var runLoopSource: CFRunLoopSource?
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
        if eventTap != nil { return true }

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
                monitor.handleEvent(type: type, event: event)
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
    }

    private func handleEvent(type: CGEventType, event: CGEvent) {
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
                // Reset as soon as ⌘/⌃ is released so it only triggers when C is pressed twice while held
                cPressCount = 0
            }
            return
        }

        let keyCode = event.getIntegerValueField(.keyboardEventKeycode)

        if keyCode == Self.keyCodeC {
            if type == .keyDown {
                // Ignore OS key auto-repeat while C is held down
                let isRepeat = event.getIntegerValueField(.keyboardEventAutorepeat) != 0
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
            } else if type == .keyUp {
                isCDown = false
            }
        } else if type == .keyDown {
            // Any other key breaks the double-C sequence
            cPressCount = 0
        }
    }

    deinit {
        stop()
    }
}
