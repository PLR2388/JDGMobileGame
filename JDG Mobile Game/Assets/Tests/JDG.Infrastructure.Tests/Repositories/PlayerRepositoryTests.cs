using System.Collections.Generic;
using System.Linq;
using NSubstitute;
using NUnit.Framework;
using JDG.Domain;
using JDG.Domain.Entities;
using JDG.Domain.Enums;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Repositories;

namespace JDG.Infrastructure.Tests.Repositories
{
    [TestFixture]
    public class PlayerRepositoryTests
    {
        private PlayerRepository _repository;
        private TestCardRepository _cardRepository;

        [SetUp]
        public void SetUp()
        {
            _cardRepository = new TestCardRepository();
            _repository = new PlayerRepository(_cardRepository);
        }

        [Test]
        public void GetPlayer_ReturnsNullForNonexistentPlayer()
        {
            // Act
            var player = _repository.GetPlayer(PlayerId.Player1);

            // Assert
            Assert.IsNull(player);
        }

        [Test]
        public void SavePlayer_StoresPlayer()
        {
            // Arrange
            var player = new Player(PlayerId.Player1, new List<Card>());

            // Act
            _repository.SavePlayer(player);
            var retrieved = _repository.GetPlayer(PlayerId.Player1);

            // Assert
            Assert.IsNotNull(retrieved);
            Assert.AreEqual(PlayerId.Player1, retrieved.Id);
        }

        [Test]
        public void CreatePlayer_CreatesPlayerWithDeck()
        {
            // Arrange
            var card1 = Card.CreateInvocation(CardId.New(), "Card1", "", "", 3, 3, new[] { CardFamily.Human }, false);
            var card2 = Card.CreateInvocation(CardId.New(), "Card2", "", "", 3, 3, new[] { CardFamily.Human }, false);

            _cardRepository.RegisterCard(card1);
            _cardRepository.RegisterCard(card2);

            var deckCardIds = new[] { card1.Id, card2.Id };

            // Act
            var player = _repository.CreatePlayer(PlayerId.Player1, deckCardIds);

            // Assert
            Assert.IsNotNull(player);
            Assert.AreEqual(PlayerId.Player1, player.Id);
            Assert.AreEqual(2, player.DeckCount);
        }

        [Test]
        public void ResetPlayer_RemovesPlayer()
        {
            // Arrange
            var player = new Player(PlayerId.Player1, new List<Card>());
            _repository.SavePlayer(player);

            // Act
            _repository.ResetPlayer(PlayerId.Player1);
            var retrieved = _repository.GetPlayer(PlayerId.Player1);

            // Assert
            Assert.IsNull(retrieved);
        }

        #region Mirror (the screen of a game)

        [Test]
        public void GetPlayer_WithMirrorAttached_ReturnsWhatTheMirrorReads()
        {
            var mirror = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            var read = new Player(PlayerId.Player1, new List<Card>());
            mirror.Read(PlayerId.Player1).Returns(read);
            _repository.Attach(mirror);

            var retrieved = _repository.GetPlayer(PlayerId.Player1);

            Assert.AreSame(read, retrieved);
            mirror.Received(1).Read(PlayerId.Player1);

            // What the mirror read is stored: without the mirror, the repository gives it.
            _repository.Detach(mirror);
            Assert.AreSame(read, _repository.GetPlayer(PlayerId.Player1));
        }

        [Test]
        public void GetPlayer_WithMirrorReadingNull_ReturnsTheSavedPlayer()
        {
            var mirror = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            mirror.Read(Arg.Any<PlayerId>()).Returns((Player)null);
            var saved = new Player(PlayerId.Player1, new List<Card>());
            _repository.Attach(mirror);
            _repository.SavePlayer(saved);

            var retrieved = _repository.GetPlayer(PlayerId.Player1);

            Assert.AreSame(saved, retrieved);
            Assert.IsNull(_repository.GetPlayer(PlayerId.Player2));
        }

        [Test]
        public void SavePlayer_WithMirrorAttached_WritesThePlayerToTheMirror()
        {
            var mirror = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            var player = new Player(PlayerId.Player2, new List<Card>());
            _repository.Attach(mirror);

            _repository.SavePlayer(player);

            mirror.Received(1).Write(player);
        }

        [Test]
        public void GetPlayer_AfterDetach_ReturnsTheSavedPlayer()
        {
            var mirror = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            mirror.Read(Arg.Any<PlayerId>()).Returns(new Player(PlayerId.Player1, new List<Card>()));
            var saved = new Player(PlayerId.Player1, new List<Card>());
            _repository.Attach(mirror);
            _repository.SavePlayer(saved);
            mirror.ClearReceivedCalls();

            _repository.Detach(mirror);
            var retrieved = _repository.GetPlayer(PlayerId.Player1);
            _repository.SavePlayer(saved);

            Assert.AreSame(saved, retrieved);
            mirror.DidNotReceiveWithAnyArgs().Read(default);
            mirror.DidNotReceiveWithAnyArgs().Write(default);
        }

        [Test]
        public void Detach_OfAnotherMirror_KeepsTheAttachedOne()
        {
            var attached = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            var other = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            var read = new Player(PlayerId.Player1, new List<Card>());
            attached.Read(PlayerId.Player1).Returns(read);
            _repository.Attach(attached);

            _repository.Detach(other);

            Assert.AreSame(read, _repository.GetPlayer(PlayerId.Player1));
        }

        [Test]
        public void Attach_ReplacesTheMirrorAlreadyAttached()
        {
            var first = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            var second = Substitute.For<JDG.Application.Repositories.IPlayerMirror>();
            var read = new Player(PlayerId.Player1, new List<Card>());
            second.Read(PlayerId.Player1).Returns(read);
            _repository.Attach(first);
            _repository.Attach(second);

            var retrieved = _repository.GetPlayer(PlayerId.Player1);

            Assert.AreSame(read, retrieved);
            first.DidNotReceiveWithAnyArgs().Read(default);
        }

        #endregion
    }

    // Test double for ICardRepository
    public class TestCardRepository : JDG.Application.Repositories.ICardRepository
    {
        private readonly Dictionary<CardId, Card> _cards = new Dictionary<CardId, Card>();

        public void RegisterCard(Card card)
        {
            _cards[card.Id] = card;
        }

        public Card GetCard(CardId cardId) => _cards.ContainsKey(cardId) ? _cards[cardId] : null;

        public Card CreateCardInstance(string cardDefinitionName) => null;
        public IEnumerable<Card> GetAllCardDefinitions() => _cards.Values;
        public IEnumerable<Card> GetCardsByType(CardType type) => Enumerable.Empty<Card>();
        public IEnumerable<Card> GetCardsByFamily(CardFamily family) => Enumerable.Empty<Card>();
        public Card GetCardByTitle(string title) => null;
    }
}
