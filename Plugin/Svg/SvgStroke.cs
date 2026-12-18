using System;
using System.Collections.Generic;
using System.IO;

namespace DynamicMaps.Svg
{
    using Vector2=System.Numerics.Vector2;

    internal static class SvgStroke
    {
        internal static List<SvgPath.Contour> Outline(IReadOnlyList<SvgPath.Contour> contours,
            float width, float[] dash, float offset, string join, string cap, float miterLimit)
        {
            var outline = new List<SvgPath.Contour>();
            if (width <= 0f)
            {
                return outline;
            }

            var period = 0d;
            foreach (var length in dash)
            {
                if (length < 0f)
                {
                    throw new InvalidDataException("Negative SVG dash length.");
                }
                period += length;
            }
            if (!double.IsFinite(period))
            {
                throw new InvalidDataException("Invalid SVG dash period.");
            }

            foreach (var contour in contours)
            {
                if (contour.Points.Count < 2)
                {
                    continue;
                }

                if (period == 0d)
                {
                    AddRun(outline, contour.Points, contour.Closed, width * 0.5f, join, cap, miterLimit);
                }
                else
                {
                    foreach (var run in GetDashRuns(contour, dash, period, offset))
                    {
                        AddRun(outline, run.Points, run.Closed, width * 0.5f, join, cap, miterLimit);
                    }
                }
            }
            return outline;
        }

        private static IEnumerable<SvgPath.Contour> GetDashRuns(SvgPath.Contour contour, float[] dash, double period, float offset)
        {
            var phase = offset % period;
            if (phase < 0d)
            {
                phase += period;
            }
            var index = 0;
            while (phase >= dash[index])
            {
                phase -= dash[index];
                index = (index + 1) % dash.Length;
            }
            var remaining = dash[index] - phase;
            var points = contour.Points;
            var runs = new List<List<Vector2>>();
            List<Vector2> run = null;
            var count = contour.Closed ? points.Count : points.Count - 1;
            for (var i = 0; i < count; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                var dx = (double)b.X - a.X;
                var dy = (double)b.Y - a.Y;
                var length = Math.Sqrt(dx * dx + dy * dy);
                for (var distance = 0d; distance < length;)
                {
                    var segmentRemaining = length - distance;
                    var endsSegment = segmentRemaining <= remaining;
                    var endsDash = remaining <= segmentRemaining;
                    var nextDistance = endsSegment ? length : distance + remaining;
                    if ((index & 1) == 0 && nextDistance > distance)
                    {
                        var start = run == null ? Vector2.Lerp(a, b, (float)(distance / length)) : run[^1];
                        var end = endsSegment ? b : Vector2.Lerp(a, b, (float)(nextDistance / length));
                        if (start != end)
                        {
                            if (run == null)
                            {
                                run = [start];
                                runs.Add(run);
                            }
                            run.Add(end);
                        }
                    }

                    if (Math.Abs(nextDistance - distance) < 0.001 && Math.Abs(distance + period - distance) < 0.001)
                    {
                        throw new InvalidDataException("SVG dash pattern is too small to render.");
                    }

                    distance = nextDistance;
                    if (endsDash)
                    {
                        index = (index + 1) % dash.Length;
                        remaining = dash[index];
                        if ((index & 1) != 0 && remaining > 0d)
                        {
                            run = null;
                        }
                    }
                    else
                    {
                        remaining -= segmentRemaining;
                    }
                }
            }

            if (contour.Closed && runs.Count > 0 && runs[0][0] == points[0] && runs[^1][^1] == points[0])
            {
                if (runs.Count == 1)
                {
                    runs[0].RemoveAt(runs[0].Count - 1);
                    yield return new SvgPath.Contour(runs[0], true);
                    yield break;
                }

                for (var i = 1; i < runs[0].Count; i++)
                {
                    runs[^1].Add(runs[0][i]);
                }
                runs.RemoveAt(0);
            }

            foreach (var dashRun in runs)
            {
                yield return new SvgPath.Contour(dashRun, false);
            }
        }

        private static void AddRun(List<SvgPath.Contour> outline, List<Vector2> points, bool closed,
            float radius, string join, string cap, float miterLimit)
        {
            if (points.Count < 2)
            {
                return;
            }

            var segments = closed ? points.Count : points.Count - 1;
            var directions = new Vector2[segments];
            for (var i = 0; i < segments; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Count];
                if (a == b)
                {
                    continue;
                }

                var direction = Vector2.Normalize(b - a);
                directions[i] = direction;
                var normal = Normal(direction) * radius;
                if (!closed && cap == "square")
                {
                    if (i == 0)
                    {
                        a -= direction * radius;
                    }
                    if (i == segments - 1)
                    {
                        b += direction * radius;
                    }
                }
                AddPolygon(outline, [a - normal, b - normal, b + normal, a + normal]);
            }

            for (var i = closed ? 0 : 1; i < segments; i++)
            {
                var incoming = directions[(i + segments - 1) % segments];
                var outgoing = directions[i];
                var turn = SvgTessellator.Cross(incoming, outgoing);
                if (Math.Abs(turn) < 0.00001f)
                {
                    continue;
                }

                var center = points[i];
                var side = turn > 0f ? -radius : radius;
                var a = Normal(incoming) * side;
                var b = Normal(outgoing) * side;
                if (join == "round")
                {
                    AddArc(outline, center, a, b, turn > 0f);
                    continue;
                }

                var tip = a + incoming * (SvgTessellator.Cross(b - a, outgoing) / turn);
                if (join == "miter" && tip.LengthSquared() <= radius * radius * miterLimit * miterLimit)
                {
                    AddPolygon(outline, [center, center + a, center + tip, center + b]);
                }
                else
                {
                    AddPolygon(outline, [center, center + a, center + b]);
                }
            }

            if (!closed && cap == "round")
            {
                var start = Normal(directions[0]) * radius;
                var end = Normal(directions[^1]) * radius;
                AddArc(outline, points[0], start, -start, true);
                AddArc(outline, points[^1], -end, end, true);
            }
        }

        private static void AddArc(List<SvgPath.Contour> outline, Vector2 center, Vector2 start, Vector2 end, bool positive)
        {
            var angle = MathF.Atan2(start.Y, start.X);
            var sweep = MathF.Atan2(end.Y, end.X) - angle;
            if (positive && sweep <= 0f)
            {
                sweep += 2f * MathF.PI;
            }
            if (!positive && sweep >= 0f)
            {
                sweep -= 2f * MathF.PI;
            }
            var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (MathF.PI / 16f)));
            List<Vector2> polygon = [center, center + start];
            for (var i = 1; i < steps; i++)
            {
                var theta = angle + sweep * i / steps;
                polygon.Add(center + new Vector2(MathF.Cos(theta), MathF.Sin(theta)) * start.Length());
            }
            polygon.Add(center + end);
            AddPolygon(outline, polygon);
        }

        private static void AddPolygon(List<SvgPath.Contour> outline, List<Vector2> points)
        {
            var area = 0f;
            for (var i = 1; i + 1 < points.Count; i++)
            {
                area += SvgTessellator.Cross(points[i] - points[0], points[i + 1] - points[0]);
            }

            if (area == 0f)
            {
                return;
            }
            if (area < 0f)
            {
                points.Reverse();
            }

            outline.Add(new SvgPath.Contour(points, true));
        }

        private static Vector2 Normal(Vector2 direction) => new(-direction.Y, direction.X);
    }
}
