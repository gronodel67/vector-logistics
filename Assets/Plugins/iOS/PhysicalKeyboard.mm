#import <GameController/GameController.h>

extern "C" int VLHasPhysicalKeyboard()
{
    if (@available(iOS 14.0, *))
        return GCKeyboard.coalescedKeyboard != nil;
    return 0;
}
