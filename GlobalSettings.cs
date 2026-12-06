namespace CosmicClone
{
    public enum CloneColor
    {
        ShadowPurple,
        VoidBlack,
        CrimsonRed
    }

    public sealed class GlobalSettings
    {
        public bool ModEnabled = true;
        public int CloneCount = 1;
        public float InitialSpawnDelay = 1.5f;
        public float CloneSpacing = 1.0f;
        public int CloneDamage = 1;
        public CloneColor Color = CloneColor.ShadowPurple;
    }
}
