using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using KittyList.Core;

namespace KittyList.Windows;

/// <summary>Draws the hideouts in the den picker with plain shapes, like <see cref="CatPainter"/>.</summary>
public static class DenPainter
{
    private static readonly uint Outline = 0x6B4B3A;

    /// <param name="peek">How far the kitty is poking out, from 0 (hidden) to 1.</param>
    public static void Draw(ImDrawListPtr dl, EstateKind kind, Vector2 centre, float size, KittyCard kitty, float peek, double time)
    {
        var u = size / 2;
        var line = Math.Max(1f, size * 0.022f);
        Vector2 P(float x, float y) => centre + (new Vector2(x, y) * u);

        // The kitty goes first, so the hideout covers the rest of it.
        if (peek > 0)
        {
            var (x, hidden, shown) = kind switch
            {
                EstateKind.Apartment => (0f, 0.30f, -0.28f),
                EstateKind.FreeCompany => (0f, -0.10f, -0.62f),
                EstateKind.Shared => (0f, 0f, -0.62f),
                _ => (0f, 0f, -0.60f),
            };
            CatPainter.Head(dl, P(x, hidden + ((shown - hidden) * peek)), size * 0.50f, kitty.Coat, Mood.Happy, time, accessory: kitty.Accessory);
        }

        switch (kind)
        {
            case EstateKind.Apartment: Box(dl, P, u, line); break;
            case EstateKind.FreeCompany: Tower(dl, P, u, line); break;
            case EstateKind.Shared: Fort(dl, P, u, line); break;
            default: Cottage(dl, P, u, line); break;
        }
    }

    private static uint Rgb(uint rgb) => ImGui.GetColorU32(Theme.Hex(rgb));

    private static void Shape(ImDrawListPtr dl, uint fill, float line, params ReadOnlySpan<Vector2> corners)
    {
        // Corners run clockwise, so ImGui smooths the edges.
        Span<Vector2> points = stackalloc Vector2[corners.Length];
        corners.CopyTo(points);
        dl.AddConvexPolyFilled(ref points[0], points.Length, Rgb(fill));
        dl.AddPolyline(ref points[0], points.Length, Rgb(Outline), ImDrawFlags.Closed, line);
    }

    private static void Cottage(ImDrawListPtr dl, Func<float, float, Vector2> p, float u, float line)
    {
        Shape(dl, 0xFFF1DC, line, p(-0.62f, 0.10f), p(0.62f, 0.10f), p(0.62f, 0.88f), p(-0.62f, 0.88f));
        Shape(dl, 0xF28B9B, line, p(-0.46f, -0.36f), p(0.46f, -0.36f), p(0.86f, 0.16f), p(-0.86f, 0.16f));
        foreach (var x in stackalloc float[] { -0.42f, 0f, 0.42f })
            dl.AddBezierCubic(p(x - 0.20f, -0.06f), p(x - 0.10f, 0.06f), p(x + 0.10f, 0.06f), p(x + 0.20f, -0.06f), Rgb(0xD96A7E), line * 1.3f);

        // A round cat door.
        dl.AddCircleFilled(p(-0.22f, 0.60f), 0.24f * u, Rgb(0x8A5A44));
        dl.AddCircle(p(-0.22f, 0.60f), 0.24f * u, Rgb(Outline), 32, line);
        dl.AddRectFilled(p(-0.46f, 0.60f), p(0.02f, 0.88f), Rgb(0x8A5A44));
        dl.AddLine(p(-0.46f, 0.60f), p(-0.46f, 0.88f), Rgb(Outline), line);
        dl.AddLine(p(0.02f, 0.60f), p(0.02f, 0.88f), Rgb(Outline), line);
        CatPainter.Paw(dl, p(-0.22f, 0.62f), 0.26f * u, Rgb(0xFFF1DC));

        Shape(dl, 0xA9DDF5, line, p(0.18f, 0.32f), p(0.48f, 0.32f), p(0.48f, 0.62f), p(0.18f, 0.62f));
        dl.AddLine(p(0.33f, 0.32f), p(0.33f, 0.62f), Rgb(Outline), line);
        dl.AddLine(p(0.18f, 0.47f), p(0.48f, 0.47f), Rgb(Outline), line);
        Ground(dl, p, u);
    }

    private static void Box(ImDrawListPtr dl, Func<float, float, Vector2> p, float u, float line)
    {
        // Open flaps, then the front of the box.
        Shape(dl, 0xE9C08F, line, p(-0.94f, -0.10f), p(-0.66f, 0.12f), p(-0.66f, 0.32f), p(-1.00f, 0.14f));
        Shape(dl, 0xE9C08F, line, p(0.94f, -0.10f), p(1.00f, 0.14f), p(0.66f, 0.32f), p(0.66f, 0.12f));
        Shape(dl, 0xD9A66C, line, p(-0.68f, 0.12f), p(0.68f, 0.12f), p(0.62f, 0.88f), p(-0.62f, 0.88f));
        dl.AddRectFilled(p(-0.10f, 0.14f), p(0.10f, 0.40f), Rgb(0xF3DDB6));
        CatPainter.Paw(dl, p(0.36f, 0.62f), 0.32f * u, Rgb(0xA9743F));
        dl.AddLine(p(-0.50f, 0.66f), p(-0.14f, 0.66f), Rgb(0xA9743F), line);
        dl.AddLine(p(-0.49f, 0.76f), p(-0.24f, 0.76f), Rgb(0xA9743F), line);
        Ground(dl, p, u);
    }

    private static void Tower(ImDrawListPtr dl, Func<float, float, Vector2> p, float u, float line)
    {
        // Two scratching posts, a high perch, a cubby and a flag.
        foreach (var side in stackalloc float[] { -1f, 1f })
        {
            Shape(dl, 0xEBD3AA, line, p((side * 0.40f) - 0.10f, -0.20f), p((side * 0.40f) + 0.10f, -0.20f), p((side * 0.40f) + 0.10f, 0.40f), p((side * 0.40f) - 0.10f, 0.40f));
            for (var y = -0.10f; y < 0.36f; y += 0.10f)
                dl.AddLine(p((side * 0.40f) - 0.09f, y), p((side * 0.40f) + 0.09f, y + 0.04f), Rgb(0xC9A878), line);
        }

        dl.AddLine(p(0.62f, -0.30f), p(0.62f, -0.92f), Rgb(Outline), line * 1.4f);
        Shape(dl, 0xF7C65B, line, p(0.62f, -0.92f), p(0.98f, -0.77f), p(0.62f, -0.62f));
        Shape(dl, 0xA88BE0, line, p(-0.74f, -0.34f), p(0.74f, -0.34f), p(0.66f, -0.14f), p(-0.66f, -0.14f));
        Shape(dl, 0xC4AEF0, line, p(-0.78f, 0.34f), p(0.78f, 0.34f), p(0.78f, 0.88f), p(-0.78f, 0.88f));
        dl.AddCircleFilled(p(0, 0.62f), 0.21f * u, Rgb(0x5B4488));
        dl.AddCircle(p(0, 0.62f), 0.21f * u, Rgb(Outline), 32, line);

        // A toy on a string.
        dl.AddLine(p(-0.02f, -0.14f), p(-0.02f, 0.10f), Rgb(Outline), line * 0.8f);
        dl.AddCircleFilled(p(-0.02f, 0.15f), 0.08f * u, Rgb(0xF28B9B));
        Ground(dl, p, u);
    }

    private static void Fort(ImDrawListPtr dl, Func<float, float, Vector2> p, float u, float line)
    {
        Shape(dl, 0x8EC9C4, line, p(0, -0.40f), p(0.92f, 0.88f), p(-0.92f, 0.88f));
        dl.AddTriangleFilled(p(0, -0.40f), p(-0.40f, 0.88f), p(-0.64f, 0.88f), Rgb(0xF9E3A8));
        dl.AddTriangleFilled(p(0, -0.40f), p(0.64f, 0.88f), p(0.40f, 0.88f), Rgb(0xF9E3A8));
        Shape(dl, 0x4F6F86, line, p(0, 0.10f), p(0.30f, 0.88f), p(-0.30f, 0.88f));

        // Fairy lights along the edges.
        for (var i = 1; i < 6; i++)
        {
            var y = -0.40f + (i * 0.21f);
            var x = i * 0.151f;
            dl.AddCircleFilled(p(-x, y), 0.055f * u, Rgb(i % 2 == 0 ? 0xFF9DB5u : 0xFFE08Au));
            dl.AddCircleFilled(p(x, y), 0.055f * u, Rgb(i % 2 == 0 ? 0xFFE08Au : 0xFF9DB5u));
        }

        // A pillow by the door.
        dl.AddRectFilled(p(-0.24f, 0.70f), p(0.24f, 0.90f), Rgb(0xF7B8C6), 0.09f * u);
        dl.AddRect(p(-0.24f, 0.70f), p(0.24f, 0.90f), Rgb(Outline), 0.09f * u, ImDrawFlags.None, line);
        Ground(dl, p, u);
    }

    private static void Ground(ImDrawListPtr dl, Func<float, float, Vector2> p, float u) =>
        dl.AddLine(p(-0.96f, 0.90f), p(0.96f, 0.90f), Rgb(0x9CC98B), u * 0.07f);
}
