using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Puts the built player into borderless fullscreen at the display's native resolution.
    ///
    /// Player Settings already ask for a fullscreen window, but that is only the *default*. Unity
    /// remembers the mode and resolution the player last ran at - in the registry under the company
    /// and product name on Windows - and restores that before the first frame. Once the game has
    /// come up windowed even once, or someone has alt-entered out of fullscreen, every later launch
    /// is windowed too and no project setting changes it. Forcing the mode here runs after the saved
    /// preference has been applied, so it wins.
    ///
    /// Alt+Enter still works afterwards: this decides the state the game starts in, it does not lock
    /// the player out of windowing it.
    /// </summary>
    public static class ScreenSetup
    {
        // The editor has no player window to resize - calling this there only fights the Game view.
        // WebGL refuses a fullscreen request that did not come from a user gesture, so the call
        // would be a guaranteed console error on that target.
#if !UNITY_EDITOR && !UNITY_WEBGL
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void GoFullscreen()
        {
            // systemWidth/Height is the display's own resolution, which Screen.width would not be
            // while the restored preference still has us in a window.
            Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight,
                FullScreenMode.FullScreenWindow);
        }
#endif
    }
}
