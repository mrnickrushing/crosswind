// Sign in with Google on iPhone and iPad (GoogleAccount.cs): Google's sign-in page in the system's secure browser
// sheet (ASWebAuthenticationSession), which shares nothing with the game and returns only the redirect Google sends to
// the game's iOS client. The game exchanges the code itself; this file only opens the sheet and passes the answer on.
#import <AuthenticationServices/AuthenticationServices.h>
#import <UIKit/UIKit.h>

extern UIViewController* UnityGetGLViewController();
extern "C" void UnitySendMessage(const char* obj, const char* method, const char* msg);

@interface CrosswindGoogleAnchor : NSObject <ASWebAuthenticationPresentationContextProviding>
@end

@implementation CrosswindGoogleAnchor
- (ASPresentationAnchor)presentationAnchorForWebAuthenticationSession:(ASWebAuthenticationSession*)session
{
    UIWindow* window = UnityGetGLViewController().view.window;
    return window != nil ? window : UIApplication.sharedApplication.windows.firstObject;
}
@end

static ASWebAuthenticationSession* crosswindGoogleSession;
static CrosswindGoogleAnchor* crosswindGoogleAnchor;

extern "C" void CrosswindGoogleOpen(const char* url, const char* scheme, const char* receiver)
{
    NSURL* page = [NSURL URLWithString:[NSString stringWithUTF8String:url]];
    NSString* callback = [NSString stringWithUTF8String:scheme];
    NSString* target = [NSString stringWithUTF8String:receiver];
    if (page == nil) { UnitySendMessage(target.UTF8String, "OnGoogleFailed", "failed"); return; }
    crosswindGoogleSession = [[ASWebAuthenticationSession alloc] initWithURL:page callbackURLScheme:callback
        completionHandler:^(NSURL* answer, NSError* error) {
            dispatch_async(dispatch_get_main_queue(), ^{
                if (answer != nil) UnitySendMessage(target.UTF8String, "OnGoogleReturn", answer.absoluteString.UTF8String);
                else UnitySendMessage(target.UTF8String, "OnGoogleFailed",
                    error.code == ASWebAuthenticationSessionErrorCodeCanceledLogin ? "cancelled" : "failed");
                crosswindGoogleSession = nil;
            });
        }];
    if (crosswindGoogleAnchor == nil) crosswindGoogleAnchor = [CrosswindGoogleAnchor new];
    crosswindGoogleSession.presentationContextProvider = crosswindGoogleAnchor;
    if (![crosswindGoogleSession start]) { crosswindGoogleSession = nil; UnitySendMessage(target.UTF8String, "OnGoogleFailed", "failed"); }
}
