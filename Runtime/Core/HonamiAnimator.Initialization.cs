namespace HonamiAnimationSystem.Runtime.Core
{
    public partial class HonamiAnimator
    {
        private void InitializeGraph(bool keepGraph = false, bool forceRebuildStates = false) => HonamiGraphBuilder.InitializeGraph(this, keepGraph, forceRebuildStates);
        private void PlayDefaultStates() => HonamiGraphBuilder.PlayDefaultStates(this);
    }
}
