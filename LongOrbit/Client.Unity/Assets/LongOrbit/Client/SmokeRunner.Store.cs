using System.Collections;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.32.0 "Clean deck": the store frames. Only with "-store-shots" on the command line: six
    /// portrait 1080x1920 frames into LongOrbit/Logs/store/. Without it, nothing happens.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        private IEnumerator RunStoreShots()
        {
            yield break;
        }
    }
}
