using System.Collections;
using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;
using System.Reflection;

namespace TeachersCat.Tests
{
    public sealed class MovingPlatformPathDriverTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingPlatformPathDriverTests");
            _root.transform.position = new Vector3(9000, 900, 9000);
        }

        private MovingPlatformPathDriver Create(Vector3 offset, float speed, float wait)
        {
            var go = new GameObject("DrivenPlatform");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.AddComponent<BoxCollider>().size = Vector3.one;
            var platform = go.AddComponent<MovingPlatform>();
            var driver = go.AddComponent<MovingPlatformPathDriver>();
            Set(driver, "_endOffset", offset);
            Set(driver, "_speed", speed);
            Set(driver, "_waitAtEnds", wait);
            return driver;
        }

        private static void Set(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(target, value);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DriverMovesOnlyAtFixedStepsAndReversesAtEndpoint()
        {
            var driver = Create(Vector3.right, 2f, 0f);
            Vector3 start = driver.transform.position;
            Assert.That(driver.transform.position, Is.EqualTo(start));
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position.x, Is.EqualTo(start.x + 2f * Time.fixedDeltaTime).Within(.002f));
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position.x, Is.LessThan(start.x + 1.01f));
        }

        [UnityTest]
        public IEnumerator EndpointWaitExpiresAndReturnsInsteadOfWaitingForever()
        {
            float dt = Time.fixedDeltaTime;
            var driver = Create(Vector3.right * .125f, .125f / dt, dt * 3);
            float start = driver.transform.position.x;
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position.x, Is.EqualTo(start + .125f).Within(.002f));
            for (int i = 0; i < 3; i++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(driver.transform.position.x, Is.EqualTo(start + .125f).Within(.002f));
            }
            // 浮点时间允许额外一步，不允许永久重复重置等待。
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position.x, Is.EqualTo(start).Within(.002f));
        }

        [UnityTest]
        public IEnumerator InvalidSpeedDoesNotMovePlatform()
        {
            var driver = Create(Vector3.up, float.NaN, 0);
            Vector3 start = driver.transform.position;
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position, Is.EqualTo(start));
            Set(driver, "_speed", -1f);
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position, Is.EqualTo(start));
        }

        [UnityTest]
        public IEnumerator PauseCancelsPendingMotionAndDoesNotTeleport()
        {
            var driver = Create(Vector3.up, 2f, .2f);
            yield return new WaitForFixedUpdate();
            Vector3 before = driver.transform.position;
            driver.SetPlaying(false);
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position, Is.EqualTo(before));
            driver.SetPlaying(true);
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position.y, Is.GreaterThan(before.y));
        }
    }
}
