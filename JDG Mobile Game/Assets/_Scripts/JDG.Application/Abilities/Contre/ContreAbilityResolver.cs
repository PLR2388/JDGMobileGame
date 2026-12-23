using System;
using System.Collections.Generic;
using JDG.Domain;

namespace JDG.Application.Abilities.Contre
{
    /// <summary>
    /// Maps a Contre card's title to its <see cref="ContreAbilityName"/>.
    ///
    /// The game keeps card ScriptableObjects as pure data (no effect field) and wires
    /// effects in code keyed by title - see AbilityRegistry / GetSpecificCardAbility which
    /// match invocation cards by <c>Title</c>. This resolver follows that same convention
    /// so no schema change to the ContreCard ScriptableObject (or its 22 .asset files) is
    /// required. Matching is case-insensitive and tolerant of surrounding whitespace.
    /// </summary>
    public sealed class ContreAbilityResolver
    {
        // Titles are the exact French titles authored in the .asset files.
        private static readonly Dictionary<string, ContreAbilityName> ByTitle =
            new Dictionary<string, ContreAbilityName>(StringComparer.OrdinalIgnoreCase)
            {
                { "Assist' !", ContreAbilityName.Assist },
                { "Canard-signal", ContreAbilityName.CanardSignal },
                { "Cependant !", ContreAbilityName.Cependant },
                { "Claquement de doigts", ContreAbilityName.ClaquementDeDoigts },
                { "Classe de Segpa", ContreAbilityName.ClasseDeSegpa },
                { "Clochette de 10 grammes", ContreAbilityName.ClochetteDe10Grammes },
                { "Crotte de nez", ContreAbilityName.CrotteDeNez },
                { "Danse de la victoire", ContreAbilityName.DanseDeLaVictoire },
                { "Hitbox buguée", ContreAbilityName.HitboxBuguee },
                { "Injonction du tribunal", ContreAbilityName.InjonctionDuTribunal },
                { "Kenavo !", ContreAbilityName.Kenavo },
                { "Le cancer", ContreAbilityName.LeCancer },
                { "Le triple dwa", ContreAbilityName.LeTripleDwa },
                { "Mauvaise traduction", ContreAbilityName.MauvaiseTraduction },
                { "Repop", ContreAbilityName.Repop },
                { "Revers du droit", ContreAbilityName.ReversDuDroit },
                { "Salut métalleux", ContreAbilityName.SalutMetalleux },
                { "Sauvegarde effacée", ContreAbilityName.SauvegardeEffacee },
                { "Slime", ContreAbilityName.Slime },
                { "Steelbook vide", ContreAbilityName.SteelbookVide },
                { "Écran de fin nul", ContreAbilityName.EcranDeFinNul },
                { "Étouffé sous les jeux de merde", ContreAbilityName.EtouffeSousLesJeuxDeMerde },
            };

        /// <summary>Returns the ability name for a card title, or None if unmapped.</summary>
        public ContreAbilityName Resolve(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return ContreAbilityName.None;
            return ByTitle.TryGetValue(title.Trim(), out var name) ? name : ContreAbilityName.None;
        }

        public bool TryResolve(string title, out ContreAbilityName name)
        {
            name = Resolve(title);
            return name != ContreAbilityName.None;
        }

        /// <summary>Number of distinct Contre cards this resolver knows about.</summary>
        public int MappedCardCount => ByTitle.Count;
    }
}
