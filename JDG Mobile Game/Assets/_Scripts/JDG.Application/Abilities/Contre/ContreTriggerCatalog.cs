using System.Collections.Generic;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Single source of truth for WHEN each Contre card may be offered. Extra conditions
    /// (direct attack, free slot...) live in each ability's CanActivate via the context trigger.
    /// </summary>
    public static class ContreTriggerCatalog
    {
        private static readonly Dictionary<ContreAbilityName, ContreTrigger> Map =
            new Dictionary<ContreAbilityName, ContreTrigger>
            {
                { ContreAbilityName.CanardSignal, ContreTrigger.AttackDeclared },
                { ContreAbilityName.ClasseDeSegpa, ContreTrigger.AttackDeclared },
                { ContreAbilityName.HitboxBuguee, ContreTrigger.AttackDeclared },
                { ContreAbilityName.ReversDuDroit, ContreTrigger.AttackDeclared },
                { ContreAbilityName.EtouffeSousLesJeuxDeMerde, ContreTrigger.AttackDeclared },
                { ContreAbilityName.SalutMetalleux, ContreTrigger.AttackDeclared },
                { ContreAbilityName.Kenavo, ContreTrigger.AttackDeclared },
                { ContreAbilityName.Assist, ContreTrigger.AttackDeclared },
                { ContreAbilityName.LeCancer, ContreTrigger.CardPlayed },
                { ContreAbilityName.ClochetteDe10Grammes, ContreTrigger.CardPlayed },
                { ContreAbilityName.CrotteDeNez, ContreTrigger.CardPlayed },
                { ContreAbilityName.MauvaiseTraduction, ContreTrigger.CardPlayed },
                { ContreAbilityName.Slime, ContreTrigger.CardPlayed },
                { ContreAbilityName.InjonctionDuTribunal, ContreTrigger.CardPlayed },
                { ContreAbilityName.DanseDeLaVictoire, ContreTrigger.AttackResolved },
                { ContreAbilityName.EcranDeFinNul, ContreTrigger.AttackResolved },
                { ContreAbilityName.Repop, ContreTrigger.CardDied },
                { ContreAbilityName.Cependant, ContreTrigger.PlayerDamaged },
                { ContreAbilityName.SauvegardeEffacee, ContreTrigger.PlayerDamaged },
                { ContreAbilityName.ClaquementDeDoigts, ContreTrigger.ContrePlayed },
                { ContreAbilityName.SteelbookVide, ContreTrigger.ContrePlayed },
                { ContreAbilityName.LeTripleDwa, ContreTrigger.EndOfTurn },
            };

        public static ContreTrigger TriggerFor(ContreAbilityName ability)
            => Map.TryGetValue(ability, out var t) ? t : ContreTrigger.None;

        /// <summary>Whether the card may be offered for this trigger: its own, or the second one that its text gives it.</summary>
        public static bool Answers(ContreAbilityName ability, ContreTrigger trigger)
            => TriggerFor(ability) == trigger
               || (trigger == ContreTrigger.ContrePlayed && ability is ContreAbilityName.Slime or ContreAbilityName.InjonctionDuTribunal)
               || (trigger == ContreTrigger.SpecialSummon && ability == ContreAbilityName.LeCancer);
    }
}
