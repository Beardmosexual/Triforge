using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;

using Triforge.Modding;

namespace Triforge.Api;

/// <summary>One thing a mod lets the others use (<see cref="GameMods.OfferedBy"/>).</summary>
public sealed class ModOffer
{
    internal ModOffer(Mod mod, string name, object target, MethodInfo method) { Mod = mod; Name = name; Target = target; Method = method; }

    /// <summary>The mod it is of.</summary>
    public Mod Mod { get; }
    /// <summary>Its name in that mod: "FloorNow".</summary>
    public string Name { get; }
    /// <summary>What it gives back; void: nothing.</summary>
    public Type Gives => Method.ReturnType;
    /// <summary>What it is given, in order.</summary>
    public IReadOnlyList<Type> Takes => Method.GetParameters().Select(p => p.ParameterType).ToArray();

    internal object Target { get; }
    internal MethodInfo Method { get; }

    /// <summary>As a line to read: "Int32 FloorNow(String tower)".</summary>
    public override string ToString() => $"{Method.ReturnType.Name} {Name}({string.Join(", ", Method.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"))})";

    // Whether it can be called with that many things, and what each becomes; null: it cannot.
    internal object[] Suit(object[] given)
    {
        var takes = Method.GetParameters();
        if (given.Length > takes.Length)
            return null;
        var args = new object[takes.Length];
        for (int i = 0; i < takes.Length; i++)
            if (i >= given.Length)
            {
                if (!takes[i].HasDefaultValue)
                    return null;
                args[i] = takes[i].DefaultValue;
            }
            else if (!ModBridge.Convert(given[i], takes[i].ParameterType, out args[i]))
                return null;
        return args;
    }

    internal object Call(object[] args)
    {
        try { return Method.Invoke(Target, args); }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            // told under the mod it is of, then thrown on: who called decides what to do without it
            ModLog.Error(Mod, $"{Name}, called by another mod", ex.InnerException);
            ExceptionDispatchInfo.Throw(ex.InnerException);
            throw;
        }
    }
}

// What the mods offer each other, by the mod's id and the name.
internal static class ModOffers
{
    private static readonly Dictionary<string, List<ModOffer>> s_of = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (object Made, bool Own)> s_events = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (object Made, bool Own)> s_changes = new(StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<ModOffer> Of(string mod) => s_of.TryGetValue(mod ?? "", out var all) ? all : Array.Empty<ModOffer>();

    internal static void Add(Mod mod, string name, object target, MethodInfo method, bool again)
    {
        if (!s_of.TryGetValue(mod.Id, out var all))
            s_of[mod.Id] = all = new();
        if (again)   // (a function given by its name replaces the one of before)
            all.RemoveAll(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
        all.Add(new ModOffer(mod, name, target, method));
    }

    // (own: the mod it is of asks. It says what its thing is, also when another asked before it for something else.)
    internal static GameEvent<T> Event<T>(string name, bool own = false) => Shared<GameEvent<T>>(s_events, name, own, () => new GameEvent<T>(name));
    internal static ModValue<T> Value<T>(string name, bool own = false) => Shared<ModValue<T>>(s_changes, name, own, () => new ModValue<T>(name));

    private static TMade Shared<TMade>(Dictionary<string, (object Made, bool Own)> all, string name, bool own, Func<TMade> make) where TMade : class
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        static string Of(Type t) => t.GetGenericArguments()[0].Name;
        if (all.TryGetValue(name, out var is_))
        {
            if (is_.Made is TMade made)
            {
                if (own && !is_.Own)
                    all[name] = (made, true);
                return made;
            }
            if (!own || is_.Own)
                throw new InvalidOperationException($"\"{name}\" is of {Of(is_.Made.GetType())}, not of {Of(typeof(TMade))}");
            ModLog.Write(name.Split('.')[0], ModLogLevel.Warning, $"\"{name}\" is of {Of(typeof(TMade))}: a mod that took it for {Of(is_.Made.GetType())} is not told of it");
        }
        var mine = make();
        all[name] = (mine, own);
        return mine;
    }

    internal static ModOffer Find(string mod, string name, object[] given, out object[] args)
    {
        args = null;
        foreach (var o in Of(mod))
            if ((string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(o.Name, (given.Length == 0 ? "get_" : "set_") + name, StringComparison.OrdinalIgnoreCase))   // (a property by its own name)
                && (args = o.Suit(given)) != null)
                return o;
        return null;
    }
}

/// <summary>
/// A number, a text or anything else of a mod's that the others may change before it is used: a price, a chance, a list of enemies
/// (<see cref="ModContext.Ask{T}"/> and <see cref="GameMods.Change{T}"/>).
/// </summary>
internal sealed class ModValue<T>
{
    private readonly List<Func<T, T>> _by = new();
    private HandlerOrders _orders;
    private readonly string _name;

    internal ModValue(string name) { _name = name; }

    internal IDisposable Add(Func<T, T> change, HandlerOrder order)
    {
        ArgumentNullException.ThrowIfNull(change);
        _orders.Insert(_by, change, order);
        return new Token(() => { if (_by.Remove(change)) _orders.Removed(change); });
    }

    internal T Of(T value)
    {
        foreach (var by in _by.ToArray())
            try { value = by(value); }
            catch (Exception ex) { ModLog.HandlerFailed(_name, by, ex); }   // (without that change)
        return value;
    }

    private sealed class Token : IDisposable
    {
        private Action _end;
        public Token(Action end) { _end = end; }
        public void Dispose() { _end?.Invoke(); _end = null; }
    }
}

/// <summary>Stands in for an interface of one mod's, each of its members answered by what another mod offers.</summary>
public class ModBridge : DispatchProxy
{
    private string _mod;
    private object _target;   // (an object the other mod gave back, answered by its own members)

    /// <summary>Made by <see cref="GameMods.Get{T}"/>.</summary>
    public ModBridge() { }

    internal static object Make(Type type, string mod, object target)
    {
        object made = Create(type, typeof(ModBridge));
        ((ModBridge)made)._mod = mod;
        ((ModBridge)made)._target = target;
        return made;
    }

    // The members the other mod lacks (an empty list: it has them all).
    internal static List<string> Missing(Type type, string mod)
    {
        var missing = new List<string>();
        foreach (var m in type.GetInterfaces().Append(type).SelectMany(t => t.GetMethods()))
            if (m.IsAbstract && !ModOffers.Of(mod).Any(o => Suits(m, o.Name, o.Method)))
                missing.Add(m.Name);
        return missing;
    }

    private static bool Suits(MethodInfo asked, string name, MethodInfo has)
    {
        if (!string.Equals(asked.Name, name, StringComparison.OrdinalIgnoreCase))
            return false;
        var (a, h) = (asked.GetParameters(), has.GetParameters());
        if (a.Length > h.Length || h.Skip(a.Length).Any(p => !p.HasDefaultValue))
            return false;
        for (int i = 0; i < a.Length; i++)
            if (!MayBe(a[i].ParameterType, h[i].ParameterType))
                return false;
        return asked.ReturnType == typeof(void) || has.ReturnType != typeof(void) && MayBe(has.ReturnType, asked.ReturnType);
    }

    private static bool MayBe(Type from, Type to) =>
        to.IsAssignableFrom(from) || IsNumber(from) && IsNumber(to) || to.IsInterface && !from.IsValueType && !to.IsGenericType;

    private static bool IsNumber(Type t) => t.IsEnum || t.IsPrimitive && t != typeof(bool) && t != typeof(IntPtr) && t != typeof(UIntPtr) && t != typeof(char) || t == typeof(decimal);

    // One thing as another mod's kind of it: the same, a number or an enum of its own by value, an interface of its own by its members.
    internal static bool Convert(object value, Type to, out object made)
    {
        made = value;
        if (value == null)
            return !to.IsValueType || Nullable.GetUnderlyingType(to) != null;
        if (to == typeof(void) || to.IsInstanceOfType(value))
            return true;
        to = Nullable.GetUnderlyingType(to) ?? to;
        var from = value.GetType();
        if (IsNumber(from) && IsNumber(to))
            try
            {
                object plain = from.IsEnum ? System.Convert.ChangeType(value, Enum.GetUnderlyingType(from)) : value;
                made = to.IsEnum ? Enum.ToObject(to, System.Convert.ChangeType(plain, Enum.GetUnderlyingType(to))) : System.Convert.ChangeType(plain, to);
                return true;
            }
            catch (OverflowException) { return false; }
        if (!to.IsInterface || to.IsGenericType)
            return false;
        made = Make(to, null, value);
        return true;
    }

    /// <summary>Hands a call on to the other mod.</summary>
    protected override object Invoke(MethodInfo method, object[] args)
    {
        args ??= Array.Empty<object>();
        object back;
        if (_target != null)
        {
            var found = _target.GetType().GetMethods().Where(m => Suits(method, m.Name, m)).Select(m => new ModOffer(ModLoader.OwnerOf(_target.GetType().Assembly), m.Name, _target, m))
                .Select(o => (o, a: o.Suit(args))).FirstOrDefault(q => q.a != null);
            if (found.o == null)
                throw new MissingMethodException(_target.GetType().Name, method.Name);
            back = found.o.Call(found.a);
        }
        else
        {
            var offer = ModOffers.Find(_mod, method.Name, args, out var suited) ?? throw new MissingMethodException(_mod, method.Name);
            back = offer.Call(suited);
        }
        if (method.ReturnType == typeof(void))
            return null;
        return Convert(back, method.ReturnType, out object made) ? made : throw new InvalidCastException($"{method.Name} gave a {back?.GetType().Name ?? "null"}, not a {method.ReturnType.Name}");
    }
}
