using System.Collections.Concurrent;
using System.Reflection;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace Asyntai.Umbraco.Chatbot.Services;

/// <summary>
/// Name, Cultures and IsPublished of a content item, read from the item's
/// own class. Umbraco 18 moved these members to a base interface, so one
/// build can not call them directly on both Umbraco 17 and 18.
/// </summary>
internal static class PublishedMembers
{
    private static readonly ConcurrentDictionary<(Type, string), MemberInfo?> Cache = new();

    public static string Name(IPublishedContent content)
    {
        return Property(content, "Name") as string ?? string.Empty;
    }

    public static IReadOnlyDictionary<string, PublishedCultureInfo> Cultures(IPublishedContent content)
    {
        return Property(content, "Cultures") as IReadOnlyDictionary<string, PublishedCultureInfo>
            ?? new Dictionary<string, PublishedCultureInfo>();
    }

    public static bool IsPublished(IPublishedContent content, string? culture)
    {
        var method = (MethodInfo?)Cache.GetOrAdd((content.GetType(), "IsPublished()"), key =>
            Find(key.Item1, type => type.GetMethod("IsPublished", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string) }, null)));
        if (method == null)
        {
            return true;
        }
        try
        {
            return method.Invoke(content, new object?[] { culture }) is true;
        }
        catch
        {
            return false;
        }
    }

    private static object? Property(IPublishedContent content, string name)
    {
        var property = (PropertyInfo?)Cache.GetOrAdd((content.GetType(), name), key =>
            Find(key.Item1, type => type.GetProperty(key.Item2, BindingFlags.Public | BindingFlags.Instance)));
        try
        {
            return property?.GetValue(content);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The member on the class, else on any interface it implements.</summary>
    private static MemberInfo? Find(Type type, Func<Type, MemberInfo?> lookup)
    {
        try
        {
            return FindOn(type, lookup);
        }
        catch (AmbiguousMatchException)
        {
            return null;
        }
    }

    private static MemberInfo? FindOn(Type type, Func<Type, MemberInfo?> lookup)
    {
        var member = lookup(type);
        if (member != null)
        {
            return member;
        }
        foreach (var face in type.GetInterfaces())
        {
            member = lookup(face);
            if (member != null)
            {
                return member;
            }
        }
        return null;
    }
}
