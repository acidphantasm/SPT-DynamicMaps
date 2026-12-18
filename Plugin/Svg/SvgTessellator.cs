using System;
using System.Collections.Generic;

namespace DynamicMaps.Svg
{
    using Vector2=System.Numerics.Vector2;

    internal static class SvgTessellator
    {
        private readonly record struct Edge(Vector2 Start, Vector2 End)
        {
            internal float MinY
            {
                get => Math.Min(Start.Y, End.Y);
            }
            internal float MaxY
            {
                get => Math.Max(Start.Y, End.Y);
            }
            internal double Slope
            {
                get => ((double)End.X - Start.X) / ((double)End.Y - Start.Y);
            }
            internal int Winding 
            {
                get => End.Y > Start.Y ? 1 : -1;
            }
            internal double X(double y)
            {
                if (y == Start.Y)
                {
                    return Start.X;
                }
                if (y == End.Y)
                {
                    return End.X;
                }
                return Start.X + (y - Start.Y) * Slope;
            }
        }

        internal static void Fill(IReadOnlyList<SvgPath.Contour> contours, bool oddEven,
            Action<Vector2, Vector2, Vector2, Vector2> quad, Action<Vector2, Vector2> boundary)
        {
            var edges = new List<Edge>();
            var levels = new SortedSet<double>();
            foreach (var contour in contours)
            {
                var points = contour.Points;
                for (var i = 0; i < points.Count; i++)
                {
                    var a = points[i];
                    var b = points[(i + 1) % points.Count];
                    // A near-horizontal edge still changes winding between its endpoints.
                    if (a.Y == b.Y)
                    {
                        continue;
                    }

                    edges.Add(new Edge(a, b));
                    levels.Add(a.Y);
                    levels.Add(b.Y);
                }
            }

            edges.Sort((a, b) => a.MinY.CompareTo(b.MinY));
            for (var i = 0; i < edges.Count; i++)
            {
                var a = edges[i];
                for (var j = i + 1; j < edges.Count && edges[j].MinY < a.MaxY; j++)
                {
                    var b = edges[j];
                    var slope = a.Slope - b.Slope;
                    if (slope == 0d)
                    {
                        continue;
                    }

                    var crossing = b.MinY + (b.X(b.MinY) - a.X(b.MinY)) / slope;
                    if (crossing > b.MinY && crossing < Math.Min(a.MaxY, b.MaxY))
                    {
                        levels.Add(crossing);
                    }
                }
            }

            var active = new List<Edge>();
            var open = new Dictionary<(Edge Left, Edge Right), double>();
            var current = new HashSet<(Edge Left, Edge Right)>();
            var complete = new List<(Edge Left, Edge Right)>();
            var previousTop = new List<(double Left, double Right)>();
            var currentBottom = new List<(double Left, double Right)>();
            var currentTop = new List<(double Left, double Right)>();
            var edgeIndex = 0;
            var bottom = double.NegativeInfinity;

            void Emit((Edge Left, Edge Right) strip, double start, double end)
            {
                var a = new Vector2((float)strip.Left.X(start), (float)start);
                var b = new Vector2((float)strip.Right.X(start), (float)start);
                var c = new Vector2((float)strip.Right.X(end), (float)end);
                var d = new Vector2((float)strip.Left.X(end), (float)end);
                quad(a, b, c, d);
                boundary(d, a);
                boundary(b, c);
            }

            foreach (var top in levels)
            {
                if (double.IsFinite(bottom))
                {
                    active.RemoveAll(edge => edge.MaxY <= bottom);
                    while (edgeIndex < edges.Count && edges[edgeIndex].MinY <= bottom)
                    {
                        active.Add(edges[edgeIndex++]);
                    }

                    var middle = bottom + (top - bottom) * 0.5f;
                    active.Sort((a, b) => a.X(middle).CompareTo(b.X(middle)));
                    var winding = 0;
                    var inside = false;
                    Edge left = default;
                    for (var i = 0; i < active.Count;)
                    {
                        var edge = active[i++];
                        var intersection = edge.X(middle);
                        winding += edge.Winding;
                        // Matching intersections cancel before they can open an internal strip.
                        while (i < active.Count && Math.Abs(active[i].X(middle) - intersection) <= 1e-10d)
                        {
                            winding += active[i++].Winding;
                        }
                        var nextInside = oddEven ? (winding & 1) != 0 : winding != 0;
                        if (!inside && nextInside)
                        {
                            left = edge;
                        }
                        else if (inside && !nextInside && edge.X(middle) > left.X(middle))
                        {
                            var strip = (left, edge);
                            current.Add(strip);
                            open.TryAdd(strip, bottom);
                            if (edge.X(bottom) > left.X(bottom))
                            {
                                currentBottom.Add((left.X(bottom), edge.X(bottom)));
                            }
                            if (edge.X(top) > left.X(top))
                            {
                                currentTop.Add((left.X(top), edge.X(top)));
                            }
                        }
                        inside = nextInside;
                    }

                    foreach (var (strip, start) in open)
                    {
                        if (!current.Contains(strip))
                        {
                            Emit(strip, start, bottom);
                            complete.Add(strip);
                        }
                    }
                    foreach (var strip in complete)
                    {
                        open.Remove(strip);
                    }
                    current.Clear();
                    complete.Clear();

                    // Only the difference between consecutive bands is an exposed horizontal edge.
                    EmitHorizontal(currentBottom, previousTop, bottom, false, boundary);
                    EmitHorizontal(previousTop, currentBottom, bottom, true, boundary);
                    (previousTop, currentTop) = (currentTop, previousTop);
                    currentTop.Clear();
                    currentBottom.Clear();
                }
                bottom = top;
            }

            foreach (var (strip, start) in open)
            {
                Emit(strip, start, bottom);
            }
            EmitHorizontal(previousTop, currentBottom, bottom, true, boundary);
        }

        private static void EmitHorizontal(List<(double Left, double Right)> spans,
            List<(double Left, double Right)> covered, double y, bool reverse, Action<Vector2, Vector2> boundary)
        {
            var first = 0;
            foreach (var (left, right) in spans)
            {
                var start = left;
                while (first < covered.Count && covered[first].Right <= start)
                {
                    first++;
                }

                for (var i = first; i < covered.Count && covered[i].Left < right && start < right; i++)
                {
                    Emit(start, Math.Min(covered[i].Left, right));
                    start = Math.Max(start, covered[i].Right);
                }
                Emit(start, right);
            }

            void Emit(double left, double right)
            {
                if (right - left <= 0.0001f)
                {
                    return;
                }

                var a = new Vector2((float)left, (float)y);
                var b = new Vector2((float)right, (float)y);
                boundary(reverse ? b : a, reverse ? a : b);
            }
        }

        internal static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    }
}
