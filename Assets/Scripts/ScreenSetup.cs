using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Puts the built player into borderless fullscreen at the display's native resolution, and
    /// a phone at sixty frames a second (<see cref="PhoneFrameRate"/>).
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

        /// <summary>
        /// What a phone draws at. Nothing asked, so Unity gave it the phone default of thirty a
        /// second to save battery - which shows on a camera that follows a fighter across the
        /// board and on a playback of a second and a bit, where half the frames is half the walk.
        /// Sixty and not the screen's own rate: the board redraws every frame, and a 120Hz phone
        /// would spend twice the battery again on a turn-based game.
        /// </summary>
        public const int PhoneFrameRate = 60;

        // Phones only, and decided when the player is built rather than when it runs.
        // Application.isMobilePlatform is also true for the web build in a phone's browser, and
        // there a target of anything but -1 takes the page off requestAnimationFrame and onto a
        // timer, which is the one way to make a browser game stutter. Desktop and web already
        // follow the display. vSyncCount is not touched: Android and iOS ignore it.
#if UNITY_ANDROID || UNITY_IOS
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SetPhoneFrameRate()
        {
            Application.targetFrameRate = PhoneFrameRate;
        }
#endif
    }
}
