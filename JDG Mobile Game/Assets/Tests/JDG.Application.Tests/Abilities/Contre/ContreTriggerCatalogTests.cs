using JDG.Domain;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Application.Tests.Abilities.Contre
{
    [TestFixture]
    public class ContreTriggerCatalogTests
    {
        [TestCase(ContreAbilityName.CanardSignal, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.ClasseDeSegpa, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.HitboxBuguee, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.ReversDuDroit, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.EtouffeSousLesJeuxDeMerde, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.SalutMetalleux, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.Kenavo, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.Assist, ContreTrigger.AttackDeclared)]
        [TestCase(ContreAbilityName.LeCancer, ContreTrigger.CardPlayed)]
        [TestCase(ContreAbilityName.ClochetteDe10Grammes, ContreTrigger.CardPlayed)]
        [TestCase(ContreAbilityName.CrotteDeNez, ContreTrigger.CardPlayed)]
        [TestCase(ContreAbilityName.MauvaiseTraduction, ContreTrigger.CardPlayed)]
        [TestCase(ContreAbilityName.Slime, ContreTrigger.CardPlayed)]
        [TestCase(ContreAbilityName.InjonctionDuTribunal, ContreTrigger.CardPlayed)]
        [TestCase(ContreAbilityName.DanseDeLaVictoire, ContreTrigger.AttackResolved)]
        [TestCase(ContreAbilityName.EcranDeFinNul, ContreTrigger.AttackResolved)]
        [TestCase(ContreAbilityName.Repop, ContreTrigger.CardDied)]
        [TestCase(ContreAbilityName.Cependant, ContreTrigger.PlayerDamaged)]
        [TestCase(ContreAbilityName.SauvegardeEffacee, ContreTrigger.PlayerDamaged)]
        [TestCase(ContreAbilityName.ClaquementDeDoigts, ContreTrigger.ContrePlayed)]
        [TestCase(ContreAbilityName.SteelbookVide, ContreTrigger.ContrePlayed)]
        [TestCase(ContreAbilityName.LeTripleDwa, ContreTrigger.EndOfTurn)]
        public void TriggerFor_ReturnsExpectedTrigger(ContreAbilityName ability, ContreTrigger expected)
            => Assert.AreEqual(expected, ContreTriggerCatalog.TriggerFor(ability));

        [TestCase(ContreAbilityName.Slime, ContreTrigger.ContrePlayed, true)]
        [TestCase(ContreAbilityName.InjonctionDuTribunal, ContreTrigger.ContrePlayed, true)]
        [TestCase(ContreAbilityName.LeCancer, ContreTrigger.SpecialSummon, true)]
        [TestCase(ContreAbilityName.Slime, ContreTrigger.CardPlayed, true)]
        [TestCase(ContreAbilityName.Slime, ContreTrigger.SpecialSummon, false)]
        [TestCase(ContreAbilityName.ClochetteDe10Grammes, ContreTrigger.SpecialSummon, false)]
        [TestCase(ContreAbilityName.LeCancer, ContreTrigger.ContrePlayed, false)]
        public void Answers_ItsOwnTriggerAndTheSecondOneOfItsText(ContreAbilityName ability, ContreTrigger trigger, bool expected)
            => Assert.AreEqual(expected, ContreTriggerCatalog.Answers(ability, trigger));

        [Test]
        public void TriggerFor_None_ReturnsNone()
            => Assert.AreEqual(ContreTrigger.None, ContreTriggerCatalog.TriggerFor(ContreAbilityName.None));
    }
}
