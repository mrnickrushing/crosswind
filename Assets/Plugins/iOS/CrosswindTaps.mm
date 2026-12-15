// Crosswind's haptics (Game/Platform/Taps.cs): 0 tick, 1 knock, 2 good news, 3 refused. Generators are made once and
// kept prepared so the first tap isn't late. Silent on phones without a Taptic Engine.
#import <UIKit/UIKit.h>

static UIImpactFeedbackGenerator *cwLight, *cwFirm;
static UINotificationFeedbackGenerator *cwNotice;

extern "C" void CWTapFeel(int kind)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        if (!cwLight) {
            cwLight = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
            cwFirm = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleMedium];
            cwNotice = [[UINotificationFeedbackGenerator alloc] init];
        }
        switch (kind) {
            case 0: [cwLight impactOccurred]; [cwLight prepare]; break;
            case 1: [cwFirm impactOccurred]; [cwFirm prepare]; break;
            case 2: [cwNotice notificationOccurred:UINotificationFeedbackTypeSuccess]; [cwNotice prepare]; break;
            default: [cwNotice notificationOccurred:UINotificationFeedbackTypeError]; [cwNotice prepare]; break;
        }
    });
}
