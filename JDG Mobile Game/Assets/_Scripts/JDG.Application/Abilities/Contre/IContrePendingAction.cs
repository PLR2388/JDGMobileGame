namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// What a Contre card did to the action it interrupted (an attack declared but not yet resolved).
    /// The attack gate reads it once the reaction window closes.
    /// </summary>
    public interface IContrePendingAction
    {
        bool Cancelled { get; }
        /// <summary>New attack target (an IInGameInvocationCard) or null when not redirected.</summary>
        object RedirectTarget { get; }
        bool EndAttackPhase { get; }
        void Cancel();
        void Redirect(object newTarget);
        void EndPhase();
        void Reset();
    }

    public sealed class ContrePendingAction : IContrePendingAction
    {
        public bool Cancelled { get; private set; }
        public object RedirectTarget { get; private set; }
        public bool EndAttackPhase { get; private set; }

        public void Cancel() => Cancelled = true;
        public void Redirect(object newTarget) => RedirectTarget = newTarget;
        public void EndPhase() => EndAttackPhase = true;

        public void Reset()
        {
            Cancelled = false;
            RedirectTarget = null;
            EndAttackPhase = false;
        }
    }
}
