namespace JDG.Domain
{
    /// <summary>
    /// Identifies the counter effect carried by each "Contre" (counter) card.
    /// One value per playable Contre card. Cards are mapped to a value by title
    /// through the ContreAbilityResolver, mirroring how invocation abilities are
    /// keyed by <see cref="AbilityName"/> in the AbilityRegistry.
    /// </summary>
    public enum ContreAbilityName
    {
        /// <summary>No known counter effect (unmapped card).</summary>
        None,

        /// <summary>"Assist' !" - Swap a field invocation with a hand invocation.</summary>
        Assist,

        /// <summary>"Canard-signal" - Special summon a blocker when the field is empty.</summary>
        CanardSignal,

        /// <summary>"Cependant !" - Refund and double the damage just taken as life.</summary>
        Cependant,

        /// <summary>"Claquement de doigts" - Cancel an opponent Contre card to the graveyard.</summary>
        ClaquementDeDoigts,

        /// <summary>"Classe de Segpa" - Cancel the attack and end the opponent attack phase.</summary>
        ClasseDeSegpa,

        /// <summary>"Clochette de 10 grammes" - Destroy a freshly summoned bonus-effect invocation.</summary>
        ClochetteDe10Grammes,

        /// <summary>"Crotte de nez" - Deal 3 damage per invocation summoned this turn.</summary>
        CrotteDeNez,

        /// <summary>"Danse de la victoire" - The winning invocation destroys its own allies.</summary>
        DanseDeLaVictoire,

        /// <summary>"Hitbox buguée" - Cancel the attack and reflect the attacker ATK as damage.</summary>
        HitboxBuguee,

        /// <summary>"Injonction du tribunal" - Discard to cancel an opponent shiny card.</summary>
        InjonctionDuTribunal,

        /// <summary>"Kenavo !" - Strike first; cancel the attack if the attacker dies.</summary>
        Kenavo,

        /// <summary>"Le cancer" - Destroy a freshly summoned opponent invocation.</summary>
        LeCancer,

        /// <summary>"Le triple dwa" - Special summon up to 3 invocations from the graveyard.</summary>
        LeTripleDwa,

        /// <summary>"Mauvaise traduction" - Cancel an opponent Effect card to the graveyard.</summary>
        MauvaiseTraduction,

        /// <summary>"Repop" - Re-summon one of your invocations from the graveyard.</summary>
        Repop,

        /// <summary>"Revers du droit" - Cancel the attack and reflect double the attacker ATK.</summary>
        ReversDuDroit,

        /// <summary>"Salut métalleux" - Cancel the attack and take control of the attacker.</summary>
        SalutMetalleux,

        /// <summary>"Sauvegarde effacée" - Refund the damage and graveyard the turn's plays.</summary>
        SauvegardeEffacee,

        /// <summary>"Slime" - Bounce the opponent's most recent play back to hand.</summary>
        Slime,

        /// <summary>"Steelbook vide" - Cancel an opponent Contre card back into the deck.</summary>
        SteelbookVide,

        /// <summary>"Écran de fin nul" - Permanently prevent the winning invocation from attacking.</summary>
        EcranDeFinNul,

        /// <summary>"Étouffé sous les jeux de merde" - Discard to cancel the attack and destroy the attacker.</summary>
        EtouffeSousLesJeuxDeMerde
    }
}
