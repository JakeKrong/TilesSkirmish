using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Closing the game down. Three build targets behave differently enough that the call sites
    /// should not each have to remember which one they are on.
    /// </summary>
    public static class AppExit
    {
        /// <summary>
        /// False where quitting has no meaning. A WebGL player cannot close its own browser tab -
        /// Application.Quit there only stops the player loop and leaves the viewer staring at a
        /// dead canvas, which is worse than doing nothing.
        /// </summary>
        public static bool Supported
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return false;
#else
                return true;
#endif
            }
        }

        /// <summary>
        /// Whether to show a Quit button. Not on a phone, though quitting works there: its back
        /// button already does it - it arrives as Escape, which the lobby quits on - and a Quit
        /// button is not something phone apps carry. On a portrait screen it only took a corner.
        /// Kept apart from <see cref="Supported"/> because hiding the button must not also stop
        /// the back button working.
        /// </summary>
        public static bool Offered
        {
            get
            {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                return false;
#else
                return Supported;
#endif
            }
        }

        /// <summary>
        /// Leaves the room and closes the game. Photon's own ConnectionHandler disconnects from
        /// OnApplicationQuit - which the editor raises too when play mode ends - so there is no
        /// need to tear the connection down by hand first, and doing so would only risk quitting
        /// before the disconnect had a chance to go out.
        /// </summary>
        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
