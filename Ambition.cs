namespace VassalAmbitions
{
    /// <summary>What a vassal clan leader wants.</summary>
    public enum AmbitionType
    {
        Content = 0,
        MoreFiefs = 1,
        Crown = 2,
        Independence = 3
    }

    /// <summary>How far an ambition has escalated. Driven by the discontent value.</summary>
    public enum AmbitionStage
    {
        QuietWish = 0,
        OpenGrievance = 1,
        Plotting = 2,
        Action = 3
    }
}
