namespace MissionPlanner
{
    /// <summary>Counts writes made by anyone except the test harness (must stay 0).</summary>
    public static class WriteGuard
    {
        public static bool HarnessWriting;
        public static int IllegalWrites;
        public static void Check() { if (!HarnessWriting) IllegalWrites++; }
    }
}
