using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEngine;
using Vector2 = System.Numerics.Vector2;

namespace DynamicMaps.Svg
{
    internal sealed class SvgMap
    {
        internal readonly record struct Quad(UnityEngine.Vector2 A, UnityEngine.Vector2 B, UnityEngine.Vector2 C,
            UnityEngine.Vector2 D, Color32 Color, bool Feather = false);

        private static readonly Regex Rules = new(@"([^{}]+)\{([^{}]*)\}", RegexOptions.Compiled);
        private static readonly Regex Transforms = new(@"(\w+)\s*\(([^)]*)\)", RegexOptions.Compiled);
        private static readonly HashSet<string> PresentationProperties = new(StringComparer.Ordinal)
        {
            "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-linecap",
            "stroke-linejoin", "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "display", "opacity"
        };

        private readonly List<Quad> _quads = [];
        private readonly List<(string Name, string Declarations)> _styles = [];

        private SvgMap(XElement root)
        {
            foreach (var style in root.Descendants().Where(element => element.Name.LocalName == "style"))
            {
                var css = Regex.Replace(style.Value, @"/\*.*?\*/", "", RegexOptions.Singleline);
                foreach (Match rule in Rules.Matches(css))
                {
                    foreach (var selector in rule.Groups[1].Value.Split(','))
                    {
                        var name = selector.Trim();
                        if (!Regex.IsMatch(name, @"^\.[\w-]+$"))
                        {
                            throw new NotSupportedException($"Unsupported SVG selector '{name}'.");
                        }
                        _styles.Add((name[1..], rule.Groups[2].Value));
                    }
                }
            }

            Draw(root, new Dictionary<string, string>(), Matrix3x2.Identity, 1f);
            if (_quads.Count == 0)
            {
                throw new InvalidDataException("The SVG contains no drawable geometry.");
            }
        }

        internal static (Rect ViewBox, IReadOnlyList<Quad> Quads) Load(string path)
        {
            var root = XDocument.Load(path).Root;
            if (root?.Name.LocalName != "svg")
            {
                throw new InvalidDataException("Expected an SVG document.");
            }

            var bounds = SvgPath.ReadNumbers((string)root.Attribute("viewBox"));
            if (bounds.Length != 4 || bounds[2] <= 0f || bounds[3] <= 0f)
            {
                throw new InvalidDataException("Expected an SVG viewBox with positive dimensions.");
            }

            var map = new SvgMap(root);
            return (new Rect(bounds[0], bounds[1], bounds[2], bounds[3]), map._quads);
        }

        private void Draw(XElement element, Dictionary<string, string> inherited, Matrix3x2 parent, float parentOpacity)
        {
            var name = element.Name.LocalName;
            if (name is "defs" or "style" or "title" or "desc" or "metadata")
            {
                return;
            }

            var style = new Dictionary<string, string>(inherited);
            style.Remove("opacity");
            foreach (var attribute in element.Attributes())
            {
                if (PresentationProperties.Contains(attribute.Name.LocalName))
                {
                    style[attribute.Name.LocalName] = attribute.Value;
                }
            }

            var classes = ((string)element.Attribute("class") ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            foreach (var (className, declarations) in _styles)
            {
                if (classes.Contains(className))
                {
                    ApplyStyle(style, declarations);
                }
            }
            ApplyStyle(style, (string)element.Attribute("style"));
            if (style.GetValueOrDefault("display") == "none")
            {
                return;
            }

            var opacity = parentOpacity * ReadOpacity(style, "opacity");
            if (opacity <= 0f)
            {
                return;
            }

            var transform = ReadTransform((string)element.Attribute("transform")) * parent;
            if (name is "svg" or "g")
            {
                foreach (var child in element.Elements())
                {
                    Draw(child, style, transform, opacity);
                }
                return;
            }

            var fill = ReadColor(style.GetValueOrDefault("fill", "black"), opacity * ReadOpacity(style, "fill-opacity"));
            var stroke = ReadColor(style.GetValueOrDefault("stroke", "none"), opacity * ReadOpacity(style, "stroke-opacity"));
            if (fill.a == 0 && stroke.a == 0)
            {
                return;
            }

            var path = ReadShape(element);
            if (fill.a != 0 && name != "line")
            {
                AddPaint(path, style.GetValueOrDefault("fill-rule") == "evenodd", transform, fill);
            }

            if (stroke.a != 0)
            {
                var dash = SvgPath.ReadNumbers(style.GetValueOrDefault("stroke-dasharray"));
                if (dash.Length % 2 != 0)
                {
                    dash = [.. dash, .. dash];
                }
                var outline = SvgStroke.Outline(path, ReadLength(style.GetValueOrDefault("stroke-width", "1")),
                    dash, ReadLength(style.GetValueOrDefault("stroke-dashoffset", "0")),
                    style.GetValueOrDefault("stroke-linejoin", "miter"), style.GetValueOrDefault("stroke-linecap", "butt"),
                    ReadLength(style.GetValueOrDefault("stroke-miterlimit", "4")));
                AddPaint(outline, false, transform, stroke);
            }
        }

        private void AddPaint(IReadOnlyList<SvgPath.Contour> path, bool oddEven, Matrix3x2 transform, Color32 color)
        {
            var mirrored = transform.GetDeterminant() < 0f;
            var edges = new List<(UnityEngine.Vector2 Start, UnityEngine.Vector2 End)>();
            UnityEngine.Vector2 Transform(Vector2 value)
            {
                var point = Vector2.Transform(value, transform);
                return new UnityEngine.Vector2(point.X, point.Y);
            }

            SvgTessellator.Fill(path, oddEven,
                (a, b, c, d) => _quads.Add(mirrored
                    ? new Quad(Transform(b), Transform(a), Transform(d), Transform(c), color)
                    : new Quad(Transform(a), Transform(b), Transform(c), Transform(d), color)),
                (a, b) =>
                {
                    if (Vector2.DistanceSquared(a, b) > 0.00000001f)
                    {
                        edges.Add(mirrored ? (Transform(b), Transform(a)) : (Transform(a), Transform(b)));
                    }
                });
            foreach (var (start, end) in edges)
            {
                _quads.Add(new Quad(start, end, end, start, color, true));
            }
        }

        private static List<SvgPath.Contour> ReadShape(XElement element)
        {
            const float tolerance = 0.12f;
            float Length(string attribute) => ReadLength((string)element.Attribute(attribute) ?? "0");
            var name = element.Name.LocalName;
            switch (name)
            {
                case "path":
                    return SvgPath.Parse((string)element.Attribute("d") ?? "", tolerance);
                case "polygon":
                case "polyline":
                    var coordinates = SvgPath.ReadNumbers((string)element.Attribute("points"));
                    if (coordinates.Length < 2 || coordinates.Length % 2 != 0)
                    {
                        throw new InvalidDataException("Invalid SVG polygon or polyline coordinates.");
                    }

                    var points = new List<Vector2>(coordinates.Length / 2);
                    for (var i = 0; i < coordinates.Length; i += 2)
                    {
                        var point = new Vector2(coordinates[i], coordinates[i + 1]);
                        if (points.Count == 0 || points[^1] != point)
                        {
                            points.Add(point);
                        }
                    }
                    if (name == "polygon" && points.Count > 1 && points[0] == points[^1])
                    {
                        points.RemoveAt(points.Count - 1);
                    }
                    return [new SvgPath.Contour(points, name == "polygon")];
                case "line":
                    return [new SvgPath.Contour([new Vector2(Length("x1"), Length("y1")), new Vector2(Length("x2"), Length("y2"))], false)];
                case "rect":
                    var x = Length("x");
                    var y = Length("y");
                    var right = x + Length("width");
                    var bottom = y + Length("height");
                    return [new SvgPath.Contour([new Vector2(x, y), new Vector2(right, y), new Vector2(right, bottom), new Vector2(x, bottom)], true)];
                case "circle":
                case "ellipse":
                    var center = new Vector2(Length("cx"), Length("cy"));
                    var rx = Length(name == "circle" ? "r" : "rx");
                    var ry = Length(name == "circle" ? "r" : "ry");
                    if (rx <= 0f || ry <= 0f)
                    {
                        return [];
                    }
                    Vector2 Point(float dx, float dy) => center + new Vector2(dx * rx, dy * ry);
                    const float tangent = 0.55228475f;
                    List<Vector2> circle = [Point(1f, 0f)];
                    SvgPath.AddCurve(circle, circle[^1], Point(1f, tangent), Point(tangent, 1f), Point(0f, 1f), tolerance);
                    SvgPath.AddCurve(circle, circle[^1], Point(-tangent, 1f), Point(-1f, tangent), Point(-1f, 0f), tolerance);
                    SvgPath.AddCurve(circle, circle[^1], Point(-1f, -tangent), Point(-tangent, -1f), Point(0f, -1f), tolerance);
                    SvgPath.AddCurve(circle, circle[^1], Point(tangent, -1f), Point(1f, -tangent), circle[0], tolerance);
                    circle.RemoveAt(circle.Count - 1);
                    return [new SvgPath.Contour(circle, true)];
                default:
                    throw new NotSupportedException($"Unsupported SVG element '{name}'.");
            }
        }

        private static Matrix3x2 ReadTransform(string value)
        {
            var matrix = Matrix3x2.Identity;
            foreach (Match transform in Transforms.Matches(value ?? ""))
            {
                var args = SvgPath.ReadNumbers(transform.Groups[2].Value);
                var next = transform.Groups[1].Value switch
                {
                    "translate" when args.Length is 1 or 2 => Matrix3x2.CreateTranslation(args[0], args.Length == 2 ? args[1] : 0f),
                    "rotate" when args.Length == 1 => Matrix3x2.CreateRotation(args[0] * MathF.PI / 180f),
                    "rotate" when args.Length == 3 => Matrix3x2.CreateRotation(args[0] * MathF.PI / 180f, new Vector2(args[1], args[2])),
                    "scale" when args.Length is 1 or 2 => Matrix3x2.CreateScale(args[0], args.Length == 2 ? args[1] : args[0]),
                    "matrix" when args.Length == 6 => new Matrix3x2(args[0], args[1], args[2], args[3], args[4], args[5]),
                    _ => throw new NotSupportedException($"Unsupported SVG transform '{transform.Value}'.")
                };
                matrix = next * matrix;
            }
            return matrix;
        }

        private static void ApplyStyle(Dictionary<string, string> style, string declarations)
        {
            foreach (var declaration in (declarations ?? "").Split(';'))
            {
                var colon = declaration.IndexOf(':');
                if (colon > 0)
                {
                    style[declaration[..colon].Trim()] = declaration[(colon + 1)..].Trim();
                }
            }
        }

        private static float ReadLength(string value)
        {
            value = value.Trim();
            return SvgPath.Number(value.EndsWith("px", StringComparison.OrdinalIgnoreCase) ? value[..^2] : value);
        }

        private static float ReadOpacity(Dictionary<string, string> style, string property)
        {
            var value = style.GetValueOrDefault(property, "1").Trim();
            var opacity = value.EndsWith("%", StringComparison.Ordinal)
                ? SvgPath.Number(value[..^1]) * 0.01f : SvgPath.Number(value);
            return Math.Clamp(opacity, 0f, 1f);
        }

        private static Color32 ReadColor(string paint, float opacity)
        {
            if (paint.Equals("none", StringComparison.OrdinalIgnoreCase) || opacity <= 0f)
            {
                return default;
            }

            if (paint.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase) && paint.EndsWith(')'))
            {
                var channels = paint[5..^1].Split(',');
                if (channels.Length == 4 &&
                    byte.TryParse(channels[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var red) &&
                    byte.TryParse(channels[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var green) &&
                    byte.TryParse(channels[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var blue) &&
                    float.TryParse(channels[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var alpha) &&
                    float.IsFinite(alpha))
                {
                    return new Color32(red, green, blue, (byte)Math.Round(255f * Math.Clamp(alpha, 0f, 1f) * opacity));
                }
            }

            if (paint.StartsWith('#'))
            {
                var hex = paint[1..];
                if (hex.Length is 3 or 4)
                {
                    hex = string.Concat(hex.Select(c => new string(c, 2)));
                }
                if ((hex.Length is 6 or 8) && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgba))
                {
                    if (hex.Length == 6)
                    {
                        rgba = (rgba << 8) | 255u;
                    }
                    return new Color32((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8),
                        (byte)Math.Round((byte)rgba * opacity));
                }
            }
            else
            {
                var named = System.Drawing.Color.FromName(paint);
                if (named.IsKnownColor)
                {
                    return new Color32(named.R, named.G, named.B, (byte)Math.Round(named.A * opacity));
                }
            }

            throw new NotSupportedException($"Unsupported SVG paint '{paint}'.");
        }
    }
}
