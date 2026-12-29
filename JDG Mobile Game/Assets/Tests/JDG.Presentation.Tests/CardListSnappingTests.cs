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

        // the last card is whole at 94 only, 4 units after the place of a card
        [TestCase(94f, 94f)]
        [TestCase(93f, 94f)]
        [TestCase(91f, 90f)]
        public void TheEndOfAListIsARestingPlaceToo(float stops, float rests)
        {
            Assert.AreEqual(rests / 94f, CardListSnapping.Target(stops / 94f, 0f, Rate, 94f, Pitch), 1e-5f);
        }

        // the finger goes left: the next card comes
        [TestCase(30f, 30f, -2f, 0.1f, 40f, TestName = "AFlickThatTheListLost_TurnsACard_ToTheLeft")]
        [TestCase(30f, 30f, 2f, 0.1f, 20f, TestName = "AFlickThatTheListLost_TurnsACard_ToTheRight")]
        [TestCase(30f, 50f, -8f, 0.1f, 50f, TestName = "AFlickThatTheListFollowed_IsLeftAsItIs")]
        [TestCase(30f, 30f, -2f, 0.5f, 30f, TestName = "AShortSlowDrag_ComesBack")]
        [TestCase(30f, 30f, -0.5f, 0.1f, 30f, TestName = "ATapThatSlips_ComesBack")]
        [TestCase(0f, 0f, 8f, 0.1f, 0f, TestName = "AFlickBeforeTheFirstCard_StaysThere")]
        [TestCase(94f, 94f, -8f, 0.1f, 94f, TestName = "AFlickAfterTheEnd_StaysThere")]
        [TestCase(90f, 90f, -8f, 0.1f, 94f, TestName = "AFlickFromTheLastCard_ReachesTheEnd")]
        [TestCase(94f, 94f, 8f, 0.1f, 80f, TestName = "AFlickBackFromTheEnd_TurnsACard")]
        // a second flick, begun while the list was still nearer to the card before
        [TestCase(30f, 20f, -8f, 0.1f, 40f, TestName = "AFlickToTheLeft_DuringAMove_DoesNotGoBack")]
        [TestCase(30f, 40f, 8f, 0.1f, 20f, TestName = "AFlickToTheRight_DuringAMove_DoesNotGoBack")]
        public void AfterFlick(float start, float target, float finger, float seconds, float rests)
        {
            Assert.AreEqual(rests / 94f, CardListSnapping.AfterFlick(start / 94f, target / 94f, finger, seconds, 94f, Pitch), 1e-5f);
        }
    }
}
