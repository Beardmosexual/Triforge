using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework.Input;
using Triforge.Presentation.Input;

namespace Triforge.Api;

/// <summary>
/// An input of the player's devices: a keyboard key, or a controller's button, trigger, stick or hat direction (any
/// connected controller: the recognised ones by their layout, the others by raw button / axis / hat). A mod's settings
/// keep one as they keep a number (<c>ctx.Settings.Set("open", input)</c>).
/// </summary>
[JsonConverter(typeof(AsWord))]
public sealed class ControlInput : IEquatable<ControlInput>
{
    internal readonly InputBinding Binding;
    internal ControlInput(InputBinding b) => Binding = b;

    /// <summary>A keyboard key (else a controller input).</summary>
    public bool IsKeyboard => Binding.IsKeyboard;
    /// <summary>The key, for a keyboard input.</summary>
    public Keys? Key => Binding.IsKeyboard ? (Keys)Binding.Code : null;
    /// <summary>The name to show ("X", "Right Shift", "LB", "D-pad Up", "Button 3", "Axis 2+"...).</summary>
    public string Name => Binding.DisplayName;

    /// <summary>The same key or the same controller input (false for null).</summary>
    public bool Equals(ControlInput other) => other != null && other.Binding == Binding;
    /// <summary>True for another <see cref="ControlInput"/> of the same key or controller input.</summary>
    public override bool Equals(object obj) => Equals(obj as ControlInput);
    /// <summary>A hash that agrees with <see cref="Equals(ControlInput)"/>: equal inputs give the same.</summary>
    public override int GetHashCode() => Binding.GetHashCode();
    /// <summary>Its <see cref="Name"/>.</summary>
    public override string ToString() => Name;

    internal static ControlInput From(InputBinding b) => b.IsNone ? null : new ControlInput(b);

    /// <summary>A keyboard key, to bind from code (<see cref="GameControls.Set"/>); null for Keys.None.</summary>
    public static ControlInput OfKey(Keys key) => key == Keys.None ? null : new(InputBinding.Key(key));

    /// <summary>
    /// A controller input by its zelda3.ini name ("A", "L3", "R3", "Lb", "Rb", "Back", "LsUp"...), to
    /// read with <see cref="GameControls.IsHeld(ControlInput)"/>; null when the name is unknown.
    /// </summary>
    public static ControlInput OfController(string name) => From(InputBinding.Parse(name, false));

    /// <summary>The name <see cref="OfController"/> knows a controller input by ("L3", "Lb", "Joy Button 4"); null for a key.</summary>
    public string ControllerName => IsKeyboard ? null : Binding.IniName;

    /// <summary>
    /// The word to keep it by, the same on every computer and in every version ("Key Tab", "Pad L3"): <see cref="Parse"/> gives
    /// the input back. What the player reads is <see cref="Name"/>.
    /// </summary>
    public string Word => (IsKeyboard ? kKey : kPad) + Binding.IniName;

    private const string kKey = "Key ", kPad = "Pad ";

    /// <summary>The input of a <see cref="Word"/>; null when it is none.</summary>
    public static ControlInput Parse(string word)
    {
        word = (word ?? "").Trim();
        return word.StartsWith(kKey, StringComparison.OrdinalIgnoreCase) ? From(InputBinding.Parse(word[kKey.Length..], true))
            : word.StartsWith(kPad, StringComparison.OrdinalIgnoreCase) ? From(InputBinding.Parse(word[kPad.Length..], false)) : null;
    }

    private sealed class AsWord : JsonConverter<ControlInput>
    {
        public override ControlInput Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Parse(reader.GetString());
        public override void Write(Utf8JsonWriter writer, ControlInput input, JsonSerializerOptions options) => writer.WriteStringValue(input.Word);
    }
}
