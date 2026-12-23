using JDG.Domain;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Registers every playable Contre card's counter effect with a <see cref="ContreAbilityRegistry"/>.
    /// Mirrors SharedServicesScope.RegisterAllAbilities for the invocation ability system.
    /// </summary>
    public static class ContreAbilityRegistrar
    {
        public static void RegisterAll(ContreAbilityRegistry registry)
        {
            if (registry == null) return;

            registry.Register(ContreAbilityName.Assist, () => new AssistAbility());
            registry.Register(ContreAbilityName.CanardSignal, () => new CanardSignalAbility());
            registry.Register(ContreAbilityName.Cependant, () => new CependantAbility());
            registry.Register(ContreAbilityName.ClaquementDeDoigts, () => new ClaquementDeDoigtsAbility());
            registry.Register(ContreAbilityName.ClasseDeSegpa, () => new ClasseDeSegpaAbility());
            registry.Register(ContreAbilityName.ClochetteDe10Grammes, () => new ClochetteDe10GrammesAbility());
            registry.Register(ContreAbilityName.CrotteDeNez, () => new CrotteDeNezAbility());
            registry.Register(ContreAbilityName.DanseDeLaVictoire, () => new DanseDeLaVictoireAbility());
            registry.Register(ContreAbilityName.HitboxBuguee, () => new HitboxBugueeAbility());
            registry.Register(ContreAbilityName.InjonctionDuTribunal, () => new InjonctionDuTribunalAbility());
            registry.Register(ContreAbilityName.Kenavo, () => new KenavoAbility());
            registry.Register(ContreAbilityName.LeCancer, () => new LeCancerAbility());
            registry.Register(ContreAbilityName.LeTripleDwa, () => new LeTripleDwaAbility());
            registry.Register(ContreAbilityName.MauvaiseTraduction, () => new MauvaiseTraductionAbility());
            registry.Register(ContreAbilityName.Repop, () => new RepopAbility());
            registry.Register(ContreAbilityName.ReversDuDroit, () => new ReversDuDroitAbility());
            registry.Register(ContreAbilityName.SalutMetalleux, () => new SalutMetalleuxAbility());
            registry.Register(ContreAbilityName.SauvegardeEffacee, () => new SauvegardeEffaceeAbility());
            registry.Register(ContreAbilityName.Slime, () => new SlimeAbility());
            registry.Register(ContreAbilityName.SteelbookVide, () => new SteelbookVideAbility());
            registry.Register(ContreAbilityName.EcranDeFinNul, () => new EcranDeFinNulAbility());
            registry.Register(ContreAbilityName.EtouffeSousLesJeuxDeMerde, () => new EtouffeSousLesJeuxDeMerdeAbility());
        }
    }
}
