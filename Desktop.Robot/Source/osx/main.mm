#import <Foundation/Foundation.h>
#import <AppKit/AppKit.h>
#include <ApplicationServices/ApplicationServices.h>
#include <unistd.h>

extern "C" {
    void setMousePosition(unsigned int x, unsigned int y){
        CGPoint point;
        point.x = x;
        point.y = y;
        CGWarpMouseCursorPosition(point);
    }

    void leftMouseDown(unsigned int x, unsigned int y){
        CGEventRef mouseDown = CGEventCreateMouseEvent(
            NULL, kCGEventLeftMouseDown,
            CGPointMake(x, y),
            kCGMouseButtonLeft
        );
        CGEventPost(kCGHIDEventTap, mouseDown);
        CFRelease(mouseDown);
    }

    void leftMouseUp(unsigned int x, unsigned int y){
        CGEventRef mouseUp = CGEventCreateMouseEvent(
            NULL, kCGEventLeftMouseUp,
            CGPointMake(x, y),
            kCGMouseButtonLeft
        );
        CGEventPost(kCGHIDEventTap, mouseUp);
        CFRelease(mouseUp);
    }

    void rightMouseDown(unsigned int x, unsigned int y){
        CGEventRef mouseDown = CGEventCreateMouseEvent(
            NULL, kCGEventRightMouseDown,
            CGPointMake(x, y),
            kCGMouseButtonRight
        );
        CGEventPost(kCGHIDEventTap, mouseDown);
        CFRelease(mouseDown);
    }

    void rightMouseUp(unsigned int x, unsigned int y){
        CGEventRef mouseUp = CGEventCreateMouseEvent(
            NULL, kCGEventRightMouseUp,
            CGPointMake(x, y),
            kCGMouseButtonRight
        );
        CGEventPost(kCGHIDEventTap, mouseUp);
        CFRelease(mouseUp);
    }

    void leftClick(unsigned int x, unsigned int y){
        leftMouseDown(x, y);
        leftMouseUp(x, y);
    }

    void rightClick(unsigned int x, unsigned int y){
        rightMouseDown(x, y);
        rightMouseUp(x, y);
    }

    char* getMousePosition(){
        NSPoint mouseLoc = [NSEvent mouseLocation];
        NSString* pos = [NSString stringWithFormat:@"%.0f;%.0f", mouseLoc.x, mouseLoc.y];
        return (char*)[pos UTF8String];
    }

    char* screenResolution() {
        NSScreen* thescreen;
        id theScreens = [NSScreen screens];

        NSString * ret;
        for (thescreen in theScreens) {
            ret = [NSString stringWithFormat:@"%@x%@", [NSNumber numberWithFloat:[thescreen frame].size.width], [NSNumber numberWithFloat:[thescreen frame].size.height]];
        }
        return (char*)[ret UTF8String];
    }

    void keyDown(char ch){
        CGEventRef downEvt = CGEventCreateKeyboardEvent(NULL, 0, true);
        UniChar oneChar = ch;
        CGEventKeyboardSetUnicodeString(downEvt, 1, &oneChar);
        CGEventPost(kCGAnnotatedSessionEventTap, downEvt);
    }

    void keyUp(char ch){
        CGEventRef upEvt = CGEventCreateKeyboardEvent(NULL, 0, false);
        UniChar oneChar = ch;
        CGEventKeyboardSetUnicodeString(upEvt, 1, &oneChar);
        CGEventPost(kCGAnnotatedSessionEventTap, upEvt);
    }

    void keyPress(char ch){
        keyDown(ch);
        keyUp(ch);
    }

    // Modifiers currently held down through this library. A synthetic key event
    // doesn't inherit modifier state from earlier synthetic modifier presses, so each
    // event carries these flags explicitly. (This used to force Command onto every key
    // down instead, so KeyPress(Key.A) was Cmd+A and CombineKeys(Shift, X) was Cmd+X.)
    static CGEventFlags heldModifiers = 0;

    static CGEventFlags modifierFlagForKeyCode(CGKeyCode code){
        switch (code) {
            case 0x37: case 0x36: return kCGEventFlagMaskCommand;   // kVK_Command, kVK_RightCommand
            case 0x38: case 0x3C: return kCGEventFlagMaskShift;     // kVK_Shift, kVK_RightShift
            case 0x3A: case 0x3D: return kCGEventFlagMaskAlternate; // kVK_Option, kVK_RightOption
            case 0x3B: case 0x3E: return kCGEventFlagMaskControl;   // kVK_Control, kVK_RightControl
            case 0x3F:            return kCGEventFlagMaskSecondaryFn; // kVK_Function
            default:              return 0;
        }
    }

    static void postKeyCode(CGKeyCode code, bool down){
        CGEventFlags flag = modifierFlagForKeyCode(code);
        if (flag) heldModifiers = down ? (heldModifiers | flag) : (heldModifiers & ~flag);

        CGEventSourceRef source = CGEventSourceCreate(kCGEventSourceStateCombinedSessionState);
        CGEventRef event = CGEventCreateKeyboardEvent(source, code, down);
        CGEventSetFlags(event, heldModifiers);
        CGEventPost(kCGAnnotatedSessionEventTap, event);
        CFRelease(event);
        CFRelease(source);
    }

    void sendCommandDown(short input){
        postKeyCode((CGKeyCode)input, true);
    }

    void sendCommandUp(short input){
        postKeyCode((CGKeyCode)input, false);
    }

    void sendCommand(short input){
        sendCommandDown(input);
        sendCommandUp(input);
    }

    void verticalScroll(int value){
        CGEventSourceRef eventSource = CGEventSourceCreate(kCGEventSourceStateHIDSystemState);
        CGEventRef scrollEvent = CGEventCreateScrollWheelEvent(eventSource,
                                                              kCGScrollEventUnitPixel,
                                                              1,
                                                              value);

        CGEventPost(kCGHIDEventTap, scrollEvent);

        CFRelease(scrollEvent);
        CFRelease(eventSource);
    }
}
