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
        public IEnumerator BlockedRequestRetriesWithoutAdvancingEndpointOrWaitPhase()
        {
            float dt = Time.fixedDeltaTime;
            var driver = Create(Vector3.right * .125f, .125f / dt, dt * 2);
            Vector3 start = driver.transform.position;
            var wall = new GameObject("EndpointBlocker");
            wall.transform.SetParent(_root.transform, false);
            wall.transform.position = start + Vector3.right * .6f;
            wall.AddComponent<BoxCollider>().size = new Vector3(.1f, 3, 3);
            Physics.SyncTransforms();
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position, Is.EqualTo(start));
            driver.SetPlaying(false);
            Object.Destroy(wall);
            yield return null;
            // 暂停不会倒向或把被拒绝请求当成已经到达端点。
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position, Is.EqualTo(start));
            driver.SetPlaying(true);
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position.x, Is.EqualTo(start.x + .125f).Within(.002f));
            for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position.x, Is.InRange(start.x - .002f, start.x + .127f));
        }

        [UnityTest]
        public IEnumerator DisableEnablePreservesOriginalEndpoints()
        {
            var driver = Create(Vector3.up, 2f, 0f);
            yield return new WaitForFixedUpdate();
            Vector3 start = driver.StartWorldPosition;
            Vector3 end = driver.EndWorldPosition;
            driver.enabled = false;
            Vector3 paused = driver.transform.position;
            yield return new WaitForFixedUpdate();
            Assert.That(driver.transform.position, Is.EqualTo(paused));
            driver.enabled = true;
            yield return new WaitForFixedUpdate();
            Assert.That(driver.StartWorldPosition, Is.EqualTo(start));
            Assert.That(driver.EndWorldPosition, Is.EqualTo(end));
            Assert.That(driver.transform.position.y, Is.GreaterThan(paused.y));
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
