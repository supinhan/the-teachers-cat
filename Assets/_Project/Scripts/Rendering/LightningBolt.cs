using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>分叉闪电的折线：纯规则。主干按中点位移折成锯齿，沿途分出越来越细的枝。坐标为二维（x、y）。</summary>
    public static class LightningBolt
    {
        public struct Segment
        {
            public Vector2 A, B;
            public float Width;
        }

        private const int MainSubdivisions = 6, BranchSubdivisions = 4, MaxDepth = 3;
        private const float Roughness = .16f, BranchChance = .28f;

        /// <summary>从 top 劈到 bottom。主干的两端不偏移，一定落在 bottom 上。</summary>
        public static List<Segment> Generate(System.Random random, Vector2 top, Vector2 bottom, float width)
        {
            var result = new List<Segment>();
            Grow(random, top, bottom, width, 0, result);
            return result;
        }

        private static void Grow(System.Random random, Vector2 from, Vector2 to, float width, int depth, List<Segment> result)
        {
            var points = new List<Vector2> { from, to };
            int levels = depth == 0 ? MainSubdivisions : BranchSubdivisions;
            float offset = Vector2.Distance(from, to) * Roughness;
            for (int level = 0; level < levels; level++, offset *= .55f)
                for (int i = points.Count - 2; i >= 0; i--)
                {
                    var direction = (points[i + 1] - points[i]).normalized;
                    var normal = new Vector2(-direction.y, direction.x);
                    points.Insert(i + 1, (points[i] + points[i + 1]) / 2 + normal * ((float)random.NextDouble() * 2 - 1) * offset);
                }

            for (int i = 0; i + 1 < points.Count; i++)
            {
                // 枝越靠梢越细
                float taper = depth == 0 ? 1 : 1 - .7f * i / (points.Count - 1);
                result.Add(new Segment { A = points[i], B = points[i + 1], Width = width * taper });
                if (depth >= MaxDepth || i == 0 || random.NextDouble() > BranchChance / points.Count * 8) continue;
                var along = (points[i + 1] - points[i]).normalized;
                float side = random.NextDouble() < .5 ? -1 : 1;
                float angle = side * Mathf.Lerp(25, 60, (float)random.NextDouble()) * Mathf.Deg2Rad;
                float length = Vector2.Distance(from, to) * Mathf.Lerp(.15f, .4f, (float)random.NextDouble());
                var direction = new Vector2(along.x * Mathf.Cos(angle) - along.y * Mathf.Sin(angle), along.x * Mathf.Sin(angle) + along.y * Mathf.Cos(angle));
                Grow(random, points[i], points[i] + direction * length, width * .55f, depth + 1, result);
            }
        }
    }
}
