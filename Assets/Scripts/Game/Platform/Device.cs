namespace Crosswind.Game
{
    /// <summary>Which phone family this build is for, and the words that go with it.</summary>
    public static class Device
    {
#if UNITY_ANDROID
        public const bool Android = true;
#else
        public const bool Android = false;
#endif
        /// <summary>"Google Play" or "the App Store", for sentences about ratings and purchases.</summary>
        public static string StoreName { get { return Android ? "Google Play" : "the App Store"; } }
    }
}
