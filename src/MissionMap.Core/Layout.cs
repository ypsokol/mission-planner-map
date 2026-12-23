namespace MissionMap.Core
{
    /// <summary>
    /// Pixel distances at UI scale 1 that more than one part of the picture depends on. The scene builder
    /// decides where things go and the renderer draws them, so both read the same numbers from here;
    /// multiply by the scene scale (<see cref="Scene.K"/>) before use. Sizes that only one drawing method
    /// cares about (arrow shapes and the like) stay as literals inside that method.
    /// </summary>
    public static class Layout
    {
        // ---- info line (WP, bearing, distance, ETA) and the link pill below it
        /// <summary>Space kept free above the ring for the info line, so the ring never jumps when it appears.</summary>
        public const float InfoBand = 52f;
        /// <summary>Vertical centre of the info text.</summary>
        public const float InfoLineY = 26f;
        public const float InfoSegmentGap = 22f;
        public const float InfoPillPadX = 16f;
        public const float InfoPillHalfHeight = 18f;
        /// <summary>Vertical centre of the link pill (LINK WEAK / NO LINK / LINK BACK) with and without the info line.</summary>
        public const float LinkPillYBelowInfo = 68f, LinkPillY = 22f;

        // ---- window corners and footer
        public const float MenuBtnInset = 22f, MenuBtnRadius = 15f;
        public const float NorthX = 24f, NorthY = 26f;
        public const float ScaleBarX = 14f, ScaleBarFromBottom = 12f;
        /// <summary>Vertical centre of the heading readout: from the ring bottom (Ring), or from the top with / without the info line (Focus).</summary>
        public const float HeadingFromRingBottom = 52f, HeadingYBelowInfo = 70f, HeadingY = 18f;

        // ---- map geometry
        public const float RingMinRadius = 20f, RingMargin = 6f;
        /// <summary>Focus view: the drone sits this far down the window when the map turns with the heading.</summary>
        public const double FocusAnchorTrackUp = 0.68;
        /// <summary>Lines are clipped this far outside the visible area so their ends never show.</summary>
        public const float ClipPad = 40f;
        /// <summary>Nose line and predicted path stop this far inside the ring (Ring) or window edge (Focus).</summary>
        public const float LineEndInsetRing = 30f, LineEndInsetFocus = 4f;
        public const float MinLineLength = 20f;

        // ---- tilted disc view (ViewMode.Disc)
        /// <summary>Heading tape: side inset, top (below the info line), height, and the room under it for the course / target marks.</summary>
        public const float TapeInset = 14f, TapeTop = 44f, TapeHeight = 30f, TapeMarkBand = 34f;
        /// <summary>Tape shows this many degrees on each side of the heading.</summary>
        public const float TapeHalfSpanDeg = 100f;
        /// <summary>Disc margins and flattest / roundest allowed height-to-width ratio.</summary>
        public const float DiscMarginX = 8f, DiscBottom = 26f;
        public const double DiscMinRatio = 0.35, DiscMaxRatio = 0.75;
        /// <summary>Drone sits this far (fraction of the vertical radius) below the disc centre; flying backwards it sits above.</summary>
        public const double DiscAnchorForward = -0.12, DiscAnchorBackward = 0.30;
        /// <summary>Lines stop this far inside the disc rim; edge pointers sit this far inside it.</summary>
        public const float DiscLineInset = 14f, DiscHintInset = 8f;
        /// <summary>Corridor bars: spacing in metres at least, and in pixels at least; most bars drawn.</summary>
        public const double CorridorBarM = 18.0, CorridorBarMinPx = 14.0;
        public const int CorridorBarMax = 64;
        /// <summary>Corridor reaches this far behind the drone (metres).</summary>
        public const double CorridorBehindM = 40.0;

        // ---- predicted path ticks
        public const float TickMinSpacing = 26f, TickArrowClear = 24f;

        // ---- edge hints for waypoints that are off screen
        /// <summary>Pointer distance inside the ring edge, and the smallest radius that still allows it.</summary>
        public const float HintRingInset = 34f, HintRingMinRadius = 30f;
        /// <summary>Focus view: pointer margin from the window edge.</summary>
        public const float HintFocusMargin = 16f;
        /// <summary>Ring view: a dot this close to the rim already counts as off screen.</summary>
        public const float HintRingDotInset = 8f;
        /// <summary>Number badge sits this far behind the pointer tip.</summary>
        public const float HintBadgeBack = 22f;
        /// <summary>Two badges closer than this: the later one is dropped.</summary>
        public const float HintMinGap = 24f;
    }
}
