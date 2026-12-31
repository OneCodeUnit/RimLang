#import "../../src/RimLang.MacOS/Menu.m"
#include <assert.h>

static int opened;
static int exits;

static void Open(void) { opened++; }
static void Quit(void) { exits++; }

static void CheckDialog(NSModalResponse response, int expected) {
    NSTimer *timer = [NSTimer timerWithTimeInterval:0.1 repeats:NO block:^(NSTimer *timer) {
        [NSApp stopModalWithCode:response];
    }];
    [NSRunLoop.currentRunLoop addTimer:timer forMode:NSModalPanelRunLoopMode];
    assert(AskHowToExit() == expected);
}

int main(void) {
    @autoreleasepool {
        [NSApplication.sharedApplication setActivationPolicy:NSApplicationActivationPolicyAccessory];
        RimLangMenu *controller = [[RimLangMenu alloc] init];
        controller.openBrowser = Open;
        controller.requestExit = Quit;
        [controller install];
        [controller.item.button performClick:nil];
        assert(opened == 1 && exits == 0);

        NSMenu *menu = [controller contextMenu];
        assert(menu.numberOfItems == 2);
        [menu performActionForItemAtIndex:[menu indexOfItemWithTitle:@"Открыть RimLang"]];
        assert(opened == 2 && exits == 0);
        [menu performActionForItemAtIndex:[menu indexOfItemWithTitle:@"Выход"]];
        assert(opened == 2 && exits == 1);
        [NSStatusBar.systemStatusBar removeStatusItem:controller.item];

        CheckDialog(NSAlertFirstButtonReturn, -1);
        CheckDialog(NSAlertSecondButtonReturn, 0);
        CheckDialog(NSAlertThirdButtonReturn, 1);
        dispatch_async(dispatch_get_main_queue(), ^{ StopMenu(); });
        RunMenu(Open, Quit);
        assert(opened == 3 && exits == 1);
    }
}
