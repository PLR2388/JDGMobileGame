using JDG.Domain;
using JDG.Application.Repositories;

namespace JDG.Application.Abilities.Implementations
{
    /// <summary>
    /// Base class for equipment abilities with common IEquipmentAbility implementation.
    /// Phase 117: Added to provide default implementation for equipment abilities.
    /// </summary>
    public abstract class BaseEquipmentAbility : IEquipmentAbility, IPassiveAbility
    {
        public abstract AbilityName Name { get; }
        public abstract string Description { get; }
        public virtual bool CanAlwaysBePlaced => false;

        /// <summary>True when the invocation this equipment is on cannot attack (Armure trop lourde).</summary>
        public virtual bool PreventsAttack => false;
        public virtual AbilityTrigger Trigger => AbilityTrigger.OnEquip;

        public abstract bool CanActivate(AbilityContext context);
        public abstract AbilityResult Execute(AbilityContext context);

        /// <summary>
        /// Default implementation allows destruction.
        /// Override to prevent destruction (e.g., protection abilities).
        /// </summary>
        public virtual bool OnPreDestroy(AbilityContext context) => true;
    }

    /// <summary>
    /// Equipment ability that sets specific ATK/DEF values.
    /// Migrated from SetAtkDefAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility.
    /// Phase 159: Changed from int to float for half-star support.
    /// </summary>
    public class SetStatsEquipmentAbility : BaseEquipmentAbility
    {
        private readonly float _attack;
        private readonly float _defense;

        public override AbilityName Name { get; }
        public override string Description { get; }

        public SetStatsEquipmentAbility(float attack, float defense)
        {
            Name = AbilityName.Default;
            _attack = attack;
            _defense = defense;
            Description = $"Set ATK/DEF to {attack}/{defense}";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            if (context.TargetCard == null)
                return AbilityResult.Failure("No target card");

            // A negative value means "no change" (SetATKToOne keeps the defence, SetDefToZero keeps the attack).
            var current = context.TargetCard.Stats;
            var attack = _attack < 0 && current.HasValue ? current.Value.Attack : _attack;
            var defense = _defense < 0 && current.HasValue ? current.Value.Defense : _defense;
            context.TargetCard.SetStats(attack, defense);
            return AbilityResult.Success($"Stats set to {attack}/{defense}");
        }
    }

    /// <summary>
    /// Equipment ability that adds ATK/DEF bonuses.
    /// Migrated from EarnAtkDefAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility.
    /// Phase 159: Changed from int to float for half-star support.
    /// </summary>
    public class BonusStatsEquipmentAbility : BaseEquipmentAbility
    {
        private readonly float _attackBonus;
        private readonly float _defenseBonus;

        public override AbilityName Name { get; }
        public override string Description { get; }

        public BonusStatsEquipmentAbility(float attackBonus, float defenseBonus)
        {
            Name = AbilityName.Default;
            _attackBonus = attackBonus;
            _defenseBonus = defenseBonus;
            Description = $"+{attackBonus} ATK / +{defenseBonus} DEF";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            if (context.TargetCard == null)
                return AbilityResult.Failure("No target card");

            context.TargetCard.ModifyStats(_attackBonus, _defenseBonus);
            return AbilityResult.Success($"Added +{_attackBonus}/+{_defenseBonus}");
        }
    }

    /// <summary>
    /// Equipment ability that multiplies ATK/DEF.
    /// Migrated from MultiplyAtkDefAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility.
    /// </summary>
    public class MultiplyStatsEquipmentAbility : BaseEquipmentAbility
    {
        private readonly float _attackMultiplier;
        private readonly float _defenseMultiplier;
        private readonly bool _preventsAttack;

        public override AbilityName Name { get; }
        public override string Description { get; }
        public override bool PreventsAttack => _preventsAttack;

        public MultiplyStatsEquipmentAbility(float attackMultiplier, float defenseMultiplier, bool preventsAttack = false)
        {
            Name = AbilityName.Default;
            _attackMultiplier = attackMultiplier;
            _defenseMultiplier = defenseMultiplier;
            _preventsAttack = preventsAttack;
            Description = $"Multiply ATK by {attackMultiplier}x, DEF by {defenseMultiplier}x";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            if (context.TargetCard == null || !context.TargetCard.Stats.HasValue)
                return AbilityResult.Failure("No target card or invalid stats");

            // Phase 159: Use float for half-star support
            float newAtk = context.TargetCard.Stats.Value.Attack * _attackMultiplier;
            float newDef = context.TargetCard.Stats.Value.Defense * _defenseMultiplier;
            context.TargetCard.SetStats(newAtk, newDef);

            return AbilityResult.Success($"Stats multiplied to {newAtk}/{newDef}");
        }
    }

    /// <summary>
    /// Equipment ability that protects from destruction.
    /// Migrated from ProtectFromDestructionAbility, CantBeAttackDestroyByInvocationAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility with OnPreDestroy override.
    /// </summary>
    public class ProtectFromDestructionEquipmentAbility : BaseEquipmentAbility
    {
        public override AbilityName Name { get; }
        public override string Description { get; }

        public ProtectFromDestructionEquipmentAbility()
        {
            Name = AbilityName.Default;
            Description = "Protects from destruction";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            // This is a passive protection - marks card as protected
            return AbilityResult.Success("Card protected from destruction");
        }

        /// <summary>
        /// Prevents destruction by returning false.
        /// Equipment will be destroyed instead.
        /// </summary>
        public override bool OnPreDestroy(AbilityContext context) => false;
    }

    /// <summary>
    /// Equipment ability that cancels invocation abilities.
    /// Migrated from CancelInvocationAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility.
    /// </summary>
    public class CancelAbilitiesEquipmentAbility : BaseEquipmentAbility
    {
        public override AbilityName Name { get; }
        public override string Description { get; }

        public CancelAbilitiesEquipmentAbility()
        {
            Name = AbilityName.Default;
            Description = "Cancel equipped card's abilities";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            if (context.TargetCard == null)
                return AbilityResult.Failure("No target card");

            // Mark card abilities as canceled
            context.TargetCard.SetCancelEffect(true);
            return AbilityResult.Success("Card abilities canceled");
        }
    }

    /// <summary>
    /// Equipment ability that switches equipment to another card.
    /// Migrated from SwitchEquipmentCardAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility with CanAlwaysBePlaced = true.
    /// </summary>
    public class SwitchEquipmentAbility : BaseEquipmentAbility
    {
        private readonly IPlayerRepository _playerRepository;

        public override AbilityName Name { get; }
        public override string Description { get; }
        public override bool CanAlwaysBePlaced => true;

        public SwitchEquipmentAbility(IPlayerRepository playerRepository)
        {
            Name = AbilityName.Default;
            _playerRepository = playerRepository;
            Description = "Can be equipped to multiple cards";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return true; // Can always be placed on any card
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            return AbilityResult.Success("Equipment can be switched");
        }
    }

    /// <summary>
    /// Equipment ability that prevents attacking newly summoned opponent invocations.
    /// Migrated from PreventAttackNewOpponentInvocationAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility with OnCardPlayed trigger.
    /// </summary>
    public class PreventAttackNewCardsEquipmentAbility : BaseEquipmentAbility
    {
        public override AbilityName Name { get; }
        public override string Description { get; }
        public override AbilityTrigger Trigger => AbilityTrigger.OnCardPlayed;

        public PreventAttackNewCardsEquipmentAbility()
        {
            Name = AbilityName.Default;
            Description = "Cannot attack newly summoned opponent cards";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            // Passive restriction - block attack on newly summoned cards
            if (context.TargetCard != null)
            {
                context.TargetCard.BlockAttack();
            }
            return AbilityResult.Success("Attack restriction applied");
        }
    }

    /// <summary>
    /// Equipment ability that enables direct attack.
    /// Migrated from DirectAttackAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility.
    /// </summary>
    public class DirectAttackEquipmentAbility : BaseEquipmentAbility
    {
        public override AbilityName Name { get; }
        public override string Description { get; }

        public DirectAttackEquipmentAbility()
        {
            Name = AbilityName.Default;
            Description = "Equipped card can attack player directly";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            if (context.TargetCard == null)
                return AbilityResult.Failure("No target card");

            context.TargetCard.EnableDirectAttack();
            return AbilityResult.Success("Direct attack enabled");
        }
    }

    /// <summary>
    /// Equipment ability that provides stats based on hand card count.
    /// Migrated from EarnAtkDefAbility with hand-based calculation.
    /// Phase 117: Updated to extend BaseEquipmentAbility with OnHandChange trigger.
    /// </summary>
    public class HandBasedStatsEquipmentAbility : BaseEquipmentAbility
    {
        private readonly IPlayerRepository _playerRepository;
        private readonly float _attackPerCard;
        private readonly float _defensePerCard;

        public override AbilityName Name { get; }
        public override string Description { get; }
        public override AbilityTrigger Trigger => AbilityTrigger.OnHandChange;
        public float AttackPerCard => _attackPerCard;
        public float DefensePerCard => _defensePerCard;

        public HandBasedStatsEquipmentAbility(
            IPlayerRepository playerRepository,
            float attackPerCard,
            float defensePerCard)
        {
            Name = AbilityName.Default;
            _playerRepository = playerRepository;
            _attackPerCard = attackPerCard;
            _defensePerCard = defensePerCard;
            Description = $"+{attackPerCard} ATK / +{defensePerCard} DEF per hand card";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            if (context.TargetCard == null)
                return AbilityResult.Failure("No target card");

            var player = _playerRepository.GetPlayer(context.CurrentPlayerId);
            if (player == null)
                return AbilityResult.Failure("Player not found");

            int handCount = player.HandCount;
            // Phase 159: Use float for half-star support
            float atkBonus = handCount * _attackPerCard;
            float defBonus = handCount * _defensePerCard;

            context.TargetCard.ModifyStats(atkBonus, defBonus);
            return AbilityResult.Success($"Added +{atkBonus}/+{defBonus} based on {handCount} hand cards");
        }
    }

    /// <summary>
    /// Equipment ability that prevents being attacked by other invocations.
    /// Migrated from CantBeAttackDestroyByInvocationAbility.
    /// Phase 117: Updated to extend BaseEquipmentAbility with OnPreDestroy override.
    /// </summary>
    public class CantBeAttackedEquipmentAbility : BaseEquipmentAbility
    {
        public override AbilityName Name { get; }
        public override string Description { get; }

        public CantBeAttackedEquipmentAbility()
        {
            Name = AbilityName.Default;
            Description = "Cannot be attacked by other invocations";
        }

        public override bool CanActivate(AbilityContext context)
        {
            return context.TargetCard != null;
        }

        public override AbilityResult Execute(AbilityContext context)
        {
            // Mark card as untargetable by invocations
            if (context.TargetCard != null)
            {
                context.TargetCard.SetCantBeAttacked(true);
            }
            return AbilityResult.Success("Card cannot be attacked by invocations");
        }

        /// <summary>
        /// Prevents destruction by invocations.
        /// </summary>
        public override bool OnPreDestroy(AbilityContext context) => false;
    }

    /// <summary>
    /// Factory for creating equipment abilities.
    /// </summary>
    public class EquipmentAbilityFactory
    {
        private readonly IPlayerRepository _playerRepository;

        public EquipmentAbilityFactory(IPlayerRepository playerRepository)
        {
            _playerRepository = playerRepository;
        }

        public SetStatsEquipmentAbility CreateSetStats(float atk, float def)
        {
            return new SetStatsEquipmentAbility(atk, def);
        }

        public BonusStatsEquipmentAbility CreateBonusStats(float atk, float def)
        {
            return new BonusStatsEquipmentAbility(atk, def);
        }

        public MultiplyStatsEquipmentAbility CreateMultiplyStats(float atkMult, float defMult, bool preventsAttack = false)
        {
            return new MultiplyStatsEquipmentAbility(atkMult, defMult, preventsAttack);
        }

        public ProtectFromDestructionEquipmentAbility CreateProtectFromDestruction()
        {
            return new ProtectFromDestructionEquipmentAbility();
        }

        public CancelAbilitiesEquipmentAbility CreateCancelAbilities()
        {
            return new CancelAbilitiesEquipmentAbility();
        }

        public SwitchEquipmentAbility CreateSwitchEquipment()
        {
            return new SwitchEquipmentAbility(_playerRepository);
        }

        public PreventAttackNewCardsEquipmentAbility CreatePreventAttackNew()
        {
            return new PreventAttackNewCardsEquipmentAbility();
        }

        public DirectAttackEquipmentAbility CreateDirectAttack()
        {
            return new DirectAttackEquipmentAbility();
        }

        public HandBasedStatsEquipmentAbility CreateHandBasedStats(float atkPerCard, float defPerCard)
        {
            return new HandBasedStatsEquipmentAbility(_playerRepository, atkPerCard, defPerCard);
        }

        public CantBeAttackedEquipmentAbility CreateCantBeAttacked()
        {
            return new CantBeAttackedEquipmentAbility();
        }
    }
}
