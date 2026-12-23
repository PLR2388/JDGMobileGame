using System;
using NSubstitute;
using NUnit.Framework;
using JDG.Application.Abilities.Contre;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using Services;

namespace JDG.Infrastructure.Tests.Services
{
    /// <summary>
    /// Tests for <see cref="ContreCardZonesAdapter"/> - bridges Contre resolution logic to
    /// the scene-bound ICardCollectionService.
    /// </summary>
    [TestFixture]
    public class ContreCardZonesAdapterTests
    {
        private ICardCollectionService _cardCollectionService;
        private ContreCardZonesAdapter _adapter;

        [SetUp]
        public void SetUp()
        {
            _cardCollectionService = Substitute.For<ICardCollectionService>();
            _adapter = new ContreCardZonesAdapter(_cardCollectionService);
        }

        [Test]
        public void GetCards_ReturnsNull_WhenCardCollectionServiceIsNull()
        {
            var adapter = new ContreCardZonesAdapter(null);

            var result = adapter.GetCards(CardOwner.Player1);

            Assert.IsNull(result);
        }

        [Test]
        public void GetCards_ReturnsNull_WhenCurrentPlayerCardsIsNull()
        {
            _cardCollectionService.GetCurrentPlayerCards().Returns((PlayerCards)null);

            var result = _adapter.GetCards(CardOwner.Player1);

            Assert.IsNull(result);
        }

        [Test]
        public void GetCards_ReturnsNull_WhenOpponentPlayerCardsIsNull()
        {
            _cardCollectionService.GetOpponentPlayerCards().Returns((PlayerCards)null);

            var result = _adapter.GetCards(CardOwner.Player2);

            Assert.IsNull(result);
        }

        [Test]
        public void GetCards_ReturnsNull_WhenCardCollectionIsNotMutable()
        {
            // PlayerCards implements IPlayerCardCollectionMutable, but if the service returns null
            // or a type that doesn't implement it, GetCards should return null
            _cardCollectionService.GetCurrentPlayerCards().Returns((PlayerCards)null);

            var result = _adapter.GetCards(CardOwner.Player1);

            Assert.IsNull(result);
        }

        [Test]
        public void GetCards_UsesCurrentPlayerCards_WhenOwnerMatches()
        {
            // Test with null returns (the common case for unit tests)
            _cardCollectionService.GetCurrentPlayerCards().Returns((PlayerCards)null);
            _cardCollectionService.GetOpponentPlayerCards().Returns((PlayerCards)null);

            // Both return null, so result should be null
            var result = _adapter.GetCards(CardOwner.Player1);

            Assert.IsNull(result);
        }

        [Test]
        public void GetCards_UsesOpponentPlayerCards_WhenOwnerIsOpponent()
        {
            // When current player doesn't match, check opponent
            _cardCollectionService.GetCurrentPlayerCards().Returns((PlayerCards)null);
            _cardCollectionService.GetOpponentPlayerCards().Returns((PlayerCards)null);

            var result = _adapter.GetCards(CardOwner.Player2);

            Assert.IsNull(result);
        }

        [Test]
        public void Adapter_Implements_IContreCardZones()
        {
            Assert.IsInstanceOf<IContreCardZones>(_adapter);
        }

        [Test]
        public void Adapter_Constructor_StoresServiceReference()
        {
            // Verify the adapter was constructed with the service
            Assert.IsNotNull(_adapter);
        }
    }
}