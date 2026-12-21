using Menu;
using NUnit.Framework;

namespace JDG.Presentation.Tests
{
    [TestFixture]
    public class CardListSnappingTests
    {
        // a list that scrolls 100 units, a card every 10: card k rests at k / 10
        private const float Range = 100f;
        private const float Pitch = 10f;
        private const float Rate = 0.135f;

        [Test]
        public void ARestingListStaysOnItsCard()
        {
            Assert.AreEqual(0.3f, CardListSnapping.Target(0.3f, 0f, Rate, Range, Pitch), 1e-5f);
        }

        [TestCase(0.26f)]
        [TestCase(0.34f)]
        public void AListThatStopsNearACardComesToIt(float normalized)
        {
            Assert.AreEqual(0.3f, CardListSnapping.Target(normalized, 0f, Rate, Range, Pitch), 1e-5f);
        }

        [Test]
        public void InertiaCarriesTheListToTheCardItWouldReach()
        {
            // 100 units a second to the left carries it about 50 units further
            Assert.AreEqual(0.5f, CardListSnapping.Target(0f, -100f, Rate, Range, Pitch), 1e-5f);
        }

        [Test]
        public void TheListStaysBetweenItsFirstAndItsLastPlace()
        {
            Assert.AreEqual(0f, CardListSnapping.Target(0.02f, 500f, Rate, Range, Pitch), 1e-5f);
            Assert.AreEqual(1f, CardListSnapping.Target(0.97f, -500f, Rate, Range, Pitch), 1e-5f);
        }

        [Test]
        public void TheEndOfAListThatDoesNotEndOnACardIsItsEnd()
        {
            Assert.AreEqual(1f, CardListSnapping.Target(1f, 0f, Rate, 95f, Pitch), 1e-5f);
        }
    }
}
