using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;

namespace DynamicMaps.Svg
{
    internal sealed class SvgPath
    {
        internal const string NumberPattern = @"[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?";
        private static readonly Regex Tokens = new(NumberPattern + @"|[a-zA-Z]|[^,\s]", RegexOptions.Compiled);
        private static readonly Regex Numbers = new(NumberPattern, RegexOptions.Compiled);

        internal readonly record struct Contour(List<Vector2> Points, bool Closed);

        internal static float Number(string value)
        {
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !float.IsFinite(number))
            {
                throw new InvalidDataException($"Invalid SVG number '{value}'.");
            }

            return number;
        }

        internal static float[] ReadNumbers(string value)
        {
            var matches = Numbers.Matches(value ?? "");
            var result = new float[matches.Count];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = Number(matches[i].Value);
            }
            return result;
        }

        internal static List<Contour> Parse(string data, float tolerance)
        {
            var tokens = Tokens.Matches(data);
            var contours = new List<Contour>();
            List<Vector2> points = null;
            var index = 0;
            var position = Vector2.Zero;
            var control = Vector2.Zero;
            var command = '\0';
            var previous = '\0';

            float ReadNumber()
            {
                if (index >= tokens.Count)
                {
                    throw new InvalidDataException("Incomplete SVG path command.");
                }

                return Number(tokens[index++].Value);
            }

            Vector2 ReadPoint(Vector2 origin) => origin + new Vector2(ReadNumber(), ReadNumber());

            while (index < tokens.Count)
            {
                var token = tokens[index].Value;
                if (token.Length == 1 && char.IsLetter(token[0]))
                {
                    command = token[0];
                    index++;
                }

                var relative = char.IsLower(command);
                var operation = char.ToUpperInvariant(command);
                var origin = relative ? position : Vector2.Zero;
                if (operation == 'M')
                {
                    if (points != null)
                    {
                        contours.Add(new Contour(points, false));
                    }
                    position = ReadPoint(origin);
                    points = [position];
                    command = relative ? 'l' : 'L';
                }
                else
                {
                    if (points == null)
                    {
                        if (previous != 'Z' || operation == 'Z')
                        {
                            throw new InvalidDataException("Expected an SVG move command.");
                        }
                        points = [position];
                    }

                    switch (operation)
                    {
                        case 'L':
                            position = ReadPoint(origin);
                            AddPoint(points, position);
                            break;
                        case 'H':
                            position.X = origin.X + ReadNumber();
                            AddPoint(points, position);
                            break;
                        case 'V':
                            position.Y = origin.Y + ReadNumber();
                            AddPoint(points, position);
                            break;
                        case 'C':
                        case 'S':
                            var first = operation == 'C' ? ReadPoint(origin) :
                                previous is 'C' or 'S' ? 2f * position - control : position;
                            control = ReadPoint(origin);
                            var end = ReadPoint(origin);
                            AddCurve(points, position, first, control, end, tolerance);
                            position = end;
                            break;
                        case 'Q':
                        case 'T':
                            control = operation == 'Q' ? ReadPoint(origin) :
                                previous is 'Q' or 'T' ? 2f * position - control : position;
                            end = ReadPoint(origin);
                            AddCurve(points, position, Vector2.Lerp(position, control, 2f / 3f),
                                Vector2.Lerp(end, control, 2f / 3f), end, tolerance);
                            position = end;
                            break;
                        case 'Z':
                            position = points[0];
                            if (points.Count > 1 && points[^1] == position)
                            {
                                points.RemoveAt(points.Count - 1);
                            }
                            contours.Add(new Contour(points, true));
                            points = null;
                            command = '\0';
                            break;
                        default:
                            throw new NotSupportedException($"Unsupported SVG path command '{command}'.");
                    }
                }
                previous = operation;
            }

            if (points != null)
            {
                contours.Add(new Contour(points, false));
            }
            return contours;
        }

        internal static void AddCurve(List<Vector2> points, Vector2 a, Vector2 b, Vector2 c, Vector2 d,
            float tolerance, int depth = 0)
        {
            var deviation = Math.Max(Vector2.DistanceSquared(b, Vector2.Lerp(a, d, 1f / 3f)),
                Vector2.DistanceSquared(c, Vector2.Lerp(a, d, 2f / 3f)));
            if (depth == 12 || deviation <= tolerance * tolerance)
            {
                AddPoint(points, d);
                return;
            }

            var ab = (a + b) * 0.5f;
            var bc = (b + c) * 0.5f;
            var cd = (c + d) * 0.5f;
            var abc = (ab + bc) * 0.5f;
            var bcd = (bc + cd) * 0.5f;
            var middle = (abc + bcd) * 0.5f;
            AddCurve(points, a, ab, abc, middle, tolerance, depth + 1);
            AddCurve(points, middle, bcd, cd, d, tolerance, depth + 1);
        }

        private static void AddPoint(List<Vector2> points, Vector2 point)
        {
            if (points[^1] != point)
            {
                points.Add(point);
            }
        }
    }
}
