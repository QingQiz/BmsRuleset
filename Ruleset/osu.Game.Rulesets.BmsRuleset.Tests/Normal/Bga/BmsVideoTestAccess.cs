#nullable enable

using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using osu.Framework.Graphics.Textures;
using osu.Game.Rulesets.BmsRuleset.Media.Video.Supplemental;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Bga;

internal static class BmsVideoTestAccess
{
    private const BindingFlags instance_flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static bool IsWorkerCompleted(BmsSupplementalVideoFrameSource source) =>
        getOptionalFieldValue<Task>(source, "worker")?.IsCompleted ?? true;

    internal static int GetQueuedFrameCount(BmsSupplementalVideoFrameSource source) => queuedFrames(source).Count;

    internal static double[] GetQueuedFrameTimes(BmsSupplementalVideoFrameSource source) =>
        queuedFrames(source).Select(frame => frame.Time).ToArray();

    private static ConcurrentQueue<BmsSupplementalVideoFrame> queuedFrames(BmsSupplementalVideoFrameSource source) =>
        getRequiredFieldValue<ConcurrentQueue<BmsSupplementalVideoFrame>>(source, "queuedFrames");

    internal static BmsSupplementalVideoFrameSource? GetFrameSource(BmsSupplementalVideoDrawable drawable) =>
        getOptionalFieldValue<BmsSupplementalVideoFrameSource>(drawable, "frameSource");

    internal static bool HasTexture(BmsSupplementalVideoDrawable drawable) =>
        getOptionalFieldValue<Texture>(drawable, "texture") != null;

    private static T getRequiredFieldValue<T>(object instance, string name)
    {
        var field = instance.GetType().GetField(name, instance_flags)
                    ?? throw new InvalidOperationException($"Required field '{instance.GetType().FullName}.{name}' was not found.");
        return castRequiredValue<T>(field.GetValue(instance), $"field '{field.DeclaringType?.FullName}.{name}'");
    }

    private static T? getOptionalFieldValue<T>(object instance, string name)
        where T : class
    {
        var field = instance.GetType().GetField(name, instance_flags)
                    ?? throw new InvalidOperationException($"Required field '{instance.GetType().FullName}.{name}' was not found.");

        if (field.GetValue(instance) is not { } value)
            return null;

        return value as T
               ?? throw new InvalidOperationException($"Required field '{field.DeclaringType?.FullName}.{name}' has value type '{value.GetType().FullName}', expected '{typeof(T).FullName}'.");
    }

    private static T castRequiredValue<T>(object? value, string member)
    {
        if (value is T typed)
            return typed;

        throw new InvalidOperationException($"Required {member} has value type '{value?.GetType().FullName ?? "null"}', expected '{typeof(T).FullName}'.");
    }
}
