using System;

namespace KittyList.Core;

/// <summary>Colours somebody picked for a custom kitty, bunny or lizard. Each one is a hex colour like 0xFF8800.</summary>
[Serializable]
public class CustomColours
{
    public uint Fur { get; set; } = 0x9ADCEB;
    public uint Markings { get; set; } = 0x5FB4D3;
    public uint Muzzle { get; set; } = 0xF5FCFF;
    public uint Ears { get; set; } = 0xFFB3CF;
    public uint Eyes { get; set; } = 0x8A6BE0;

    /// <summary>The fur slowly drifts through the rainbow.</summary>
    public bool Shimmer { get; set; }

    public CustomColours Clone() => (CustomColours)this.MemberwiseClone();

    public void Tidy()
    {
        this.Fur &= 0xFFFFFF;
        this.Markings &= 0xFFFFFF;
        this.Muzzle &= 0xFFFFFF;
        this.Ears &= 0xFFFFFF;
        this.Eyes &= 0xFFFFFF;
    }

    /// <summary>Small enough to fit in a paw code.</summary>
    public uint[] Pack() => [this.Fur, this.Markings, this.Muzzle, this.Ears, this.Eyes, this.Shimmer ? 1u : 0u];

    public static CustomColours Unpack(uint[]? packed)
    {
        if (packed is not { Length: 6 }) return new();
        var colours = new CustomColours { Fur = packed[0], Markings = packed[1], Muzzle = packed[2], Ears = packed[3], Eyes = packed[4], Shimmer = packed[5] != 0 };
        colours.Tidy();
        return colours;
    }

    /// <summary>Rolls new colours that go nicely together. The shimmer switch stays as it was.</summary>
    public void Surprise(Random random)
    {
        float Between(float low, float high) => low + (random.NextSingle() * (high - low));
        var hue = random.NextSingle();
        var dark = random.Next(5) == 0;
        this.Fur = dark ? FromHsv(hue, Between(0.25f, 0.5f), Between(0.28f, 0.4f)) : FromHsv(hue, Between(0.2f, 0.6f), Between(0.85f, 1f));

        // Markings are either a deeper shade or the opposite colour.
        var other = random.Next(3) == 0 ? hue + 0.5f : hue + Between(-0.07f, 0.07f);
        this.Markings = FromHsv(other, Between(0.45f, 0.7f), dark ? Between(0.6f, 0.8f) : Between(0.6f, 0.75f));
        this.Muzzle = FromHsv(hue, Between(0.02f, 0.12f), 1f);
        this.Ears = FromHsv(random.NextSingle(), Between(0.25f, 0.4f), 1f);
        this.Eyes = FromHsv(random.NextSingle(), Between(0.5f, 0.75f), Between(0.8f, 1f));
    }

    /// <summary>The fur at one spot of the shimmer. Grey and very dark fur gets brighter, or there'd be no rainbow to see.</summary>
    public uint ShimmerAt(double place)
    {
        var (hue, saturation, value) = ToHsv(this.Fur);
        return FromHsv((float)((hue + place) % 1.0), Math.Clamp(saturation, 0.4f, 0.75f), Math.Max(value, 0.8f));
    }

    /// <summary>How bright a colour looks, from 0 (black) to 1 (white).</summary>
    public static float Brightness(uint rgb) =>
        ((((rgb >> 16) & 255) * 0.299f) + (((rgb >> 8) & 255) * 0.587f) + ((rgb & 255) * 0.114f)) / 255f;

    /// <summary>Blends two colours. 0 gives the first and 1 gives the second.</summary>
    public static uint Mix(uint a, uint b, float amount)
    {
        uint Part(int shift) => (uint)MathF.Round(((a >> shift) & 255) + ((((int)((b >> shift) & 255)) - (int)((a >> shift) & 255)) * amount)) << shift;
        return Part(16) | Part(8) | Part(0);
    }

    public static uint FromHsv(float hue, float saturation, float value)
    {
        hue = (hue - MathF.Floor(hue)) * 6;
        uint Part(float n, int shift)
        {
            var k = (n + hue) % 6;
            return (uint)MathF.Round(255 * (value - (value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0f, 1f)))) << shift;
        }

        return Part(5, 16) | Part(3, 8) | Part(1, 0);
    }

    public static (float Hue, float Saturation, float Value) ToHsv(uint rgb)
    {
        float r = ((rgb >> 16) & 255) / 255f, g = ((rgb >> 8) & 255) / 255f, b = (rgb & 255) / 255f;
        var max = Math.Max(r, Math.Max(g, b));
        var range = max - Math.Min(r, Math.Min(g, b));
        if (range <= 0) return (0, 0, max);
        var hue = max == r ? ((g - b) / range) + 6 : max == g ? ((b - r) / range) + 2 : ((r - g) / range) + 4;
        return (hue % 6 / 6, range / max, max);
    }
}
