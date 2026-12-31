#import <AppKit/AppKit.h>

typedef void (*Callback)(void);

@interface RimLangMenu : NSObject
@property(nonatomic) Callback openBrowser;
@property(nonatomic) Callback requestExit;
@property(nonatomic, strong) NSStatusItem *item;
@end

@implementation RimLangMenu

- (void)install {
    self.item = [NSStatusBar.systemStatusBar statusItemWithLength:NSVariableStatusItemLength];
    NSStatusBarButton *button = self.item.button;
    button.image = [NSImage imageWithSystemSymbolName:@"character.book.closed" accessibilityDescription:@"RimLang"];
    if (!button.image)
        button.title = @"RL";
    button.toolTip = @"RimLang";
    button.target = self;
    button.action = @selector(clicked:);
    [button sendActionOn:NSEventMaskLeftMouseUp | NSEventMaskRightMouseUp];
}

- (void)clicked:(NSStatusBarButton *)button {
    NSEvent *event = NSApp.currentEvent;
    if (event.type != NSEventTypeRightMouseUp && !(event.modifierFlags & NSEventModifierFlagControl)) {
        [self open:button];
        return;
    }

    [button highlight:YES];
    [[self contextMenu] popUpMenuPositioningItem:nil atLocation:NSMakePoint(0, NSMaxY(button.bounds)) inView:button];
    [button highlight:NO];
}

- (NSMenu *)contextMenu {
    NSMenu *menu = [[NSMenu alloc] init];
    [menu addItemWithTitle:@"Открыть RimLang" action:@selector(open:) keyEquivalent:@""].target = self;
    [menu addItemWithTitle:@"Выход" action:@selector(quit:) keyEquivalent:@""].target = self;
    return menu;
}

- (void)open:(id)sender {
    self.openBrowser();
}

- (void)quit:(id)sender {
    self.requestExit();
}

@end

void RunMenu(Callback openBrowser, Callback requestExit) {
    @autoreleasepool {
        [NSApplication.sharedApplication setActivationPolicy:NSApplicationActivationPolicyAccessory];
        RimLangMenu *menu = [[RimLangMenu alloc] init];
        menu.openBrowser = openBrowser;
        menu.requestExit = requestExit;
        [menu install];
        dispatch_async(dispatch_get_main_queue(), ^{ [menu open:nil]; });
        [NSApp run];
        [NSStatusBar.systemStatusBar removeStatusItem:menu.item];
    }
}

void StopMenu(void) {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (NSApp.modalWindow) {
            [NSApp abortModal];
            [NSApp performSelector:@selector(stop:) withObject:nil afterDelay:0];
        }
        else
            [NSApp stop:nil];
        // Wake the event loop even when shutdown came from a worker thread.
        [NSApp postEvent:[NSEvent otherEventWithType:NSEventTypeApplicationDefined
            location:NSZeroPoint modifierFlags:0 timestamp:0 windowNumber:0
            context:nil subtype:0 data1:0 data2:0] atStart:YES];
    });
}

int AskHowToExit(void) {
    NSAlert *alert = [[NSAlert alloc] init];
    alert.messageText = @"Выход из RimLang";
    alert.informativeText = @"Операция ещё выполняется. Дождаться завершения или остановить её в безопасной точке?";
    [alert addButtonWithTitle:@"Отмена"].keyEquivalent = @"\r";
    [alert addButtonWithTitle:@"Дождаться"];
    [alert addButtonWithTitle:@"Остановить"];
    [NSApp activateIgnoringOtherApps:YES];
    switch ([alert runModal]) {
        case NSAlertSecondButtonReturn: return 0;
        case NSAlertThirdButtonReturn: return 1;
        default: return -1;
    }
}
