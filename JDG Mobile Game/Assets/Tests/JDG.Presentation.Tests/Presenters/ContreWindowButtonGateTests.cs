using JDG.Presentation.Presenters;
using NUnit.Framework;
using UnityEngine;

namespace JDG.Presentation.Tests.Presenters
{
    [TestFixture]
    public class ContreWindowButtonGateTests
    {
        private GameObject _button;
        private ContreWindowButtonGate _gate;

        [SetUp]
        public void SetUp()
        {
            _button = new GameObject("NextPhaseButton");
            _gate = new ContreWindowButtonGate(_button);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_button);

        [Test]
        public void Open_HidesButton()
        {
            _gate.OnWindowOpened();
            Assert.IsFalse(_button.activeSelf);
        }

        [Test]
        public void Close_RestoresButton_WhenVisibleBeforeOpen()
        {
            _gate.OnWindowOpened();
            _gate.OnWindowClosed();
            Assert.IsTrue(_button.activeSelf);
        }

        [Test]
        public void Close_KeepsButtonHidden_WhenHiddenBeforeOpen()
        {
            _button.SetActive(false);
            _gate.OnWindowOpened();
            _gate.OnWindowClosed();
            Assert.IsFalse(_button.activeSelf);
        }

        [Test]
        public void Close_WithoutOpen_LeavesButtonUntouched()
        {
            _button.SetActive(false);
            _gate.OnWindowClosed();
            Assert.IsFalse(_button.activeSelf);
        }

        [Test]
        public void NullButton_DoesNotThrow()
        {
            var gate = new ContreWindowButtonGate(null);
            Assert.DoesNotThrow(() => { gate.OnWindowOpened(); gate.OnWindowClosed(); });
        }
    }
}
