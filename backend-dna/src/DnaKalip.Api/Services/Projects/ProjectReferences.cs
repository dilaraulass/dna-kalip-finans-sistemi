using DnaKalip.Api.Data;
using DnaKalip.Api.Dtos.Projects;
using DnaKalip.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Services.Projects;

internal static class ProjectReferences
{
    private const int MaxBytes = 2_000_000;
    private static readonly StringComparer NumberComparer = StringComparer.OrdinalIgnoreCase;
    internal sealed record Input(string Number, byte[]? Image);

    internal static List<Input>? Parse(IReadOnlyList<SaveProjectReferenceRequest?>? references,
        Dictionary<string, string[]> errors)
    {
        if (references is null) return null;
        var parsed = new List<Input>();
        if (references.Count > 6)
        {
            errors["references"] = ["En fazla 6 referans ekleyebilirsiniz."];
            return parsed;
        }
        var numbers = new HashSet<string>(NumberComparer);
        for (var index = 0; index < references.Count; index++)
        {
            var reference = references[index];
            var number = reference?.ReferenceNumber?.Trim();
            if (string.IsNullOrEmpty(number) || number.Length > 150 || number.Any(char.IsControl) || !numbers.Add(number))
            {
                errors[$"references.{index}.number"] = [$"Referans {index + 1}: Benzersiz ve en fazla 150 karakterlik bir numara girin."];
                continue;
            }
            if (!TryReadImage(reference!.Image, out var image))
                errors[$"references.{index}.image"] = [$"Referans {index + 1}: En fazla 2 MB boyutunda geçerli bir JPG, PNG veya WebP seçin."];
            parsed.Add(new(number, image));
        }
        return parsed;
    }

    internal static void Apply(Project project, List<Input>? inputs, DnaKalipDbContext db)
    {
        if (inputs is null) return;
        var tracked = db.Entry(project).State != EntityState.Detached;
        var requested = inputs.Select(i => i.Number).ToHashSet(NumberComparer);
        var existing = project.References.ToDictionary(r => r.ReferenceNumber, NumberComparer);
        foreach (var row in project.References.Where(r => !requested.Contains(r.ReferenceNumber)).ToList())
        {
            project.References.Remove(row);
            db.Remove(row);
        }
        foreach (var input in inputs)
        {
            if (!existing.TryGetValue(input.Number, out var row))
            {
                row = new ProjectReference { ProjectId = project.Id, ReferenceNumber = input.Number };
                project.References.Add(row);
                if (tracked) db.ProjectReferences.Add(row);
            }
            row.ReferenceNumber = input.Number;
            if (!(row.ImageData ?? []).AsSpan().SequenceEqual(input.Image ?? []))
                row.ImageData = input.Image;
        }
    }

    internal static string? ToDataUrl(byte[]? image) =>
        image is not null && ImageType(image) is { } type ? $"data:{type};base64,{Convert.ToBase64String(image)}" : null;

    internal static string? SanitizeImage(string? image) => TryReadImage(image, out var bytes) ? ToDataUrl(bytes) : null;

    private static bool TryReadImage(string? value, out byte[]? image)
    {
        image = null;
        if (string.IsNullOrEmpty(value)) return true;
        var separator = value.IndexOf(',');
        if (separator is < 0 or > 30 || value.Length - separator - 1 > ((MaxBytes + 2) / 3) * 4)
            return false;
        var prefix = value[..separator];
        if (prefix is not ("data:image/jpeg;base64" or "data:image/png;base64" or "data:image/webp;base64")) return false;
        try { image = Convert.FromBase64String(value[(separator + 1)..]); }
        catch (FormatException) { return false; }
        return image.Length <= MaxBytes && ImageType(image) is { } type && prefix == $"data:{type};base64";
    }

    private static string? ImageType(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 12 && data.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (data.Length >= 4 && data.StartsWith(new byte[] { 255, 216, 255 }) && data.EndsWith(new byte[] { 255, 217 })) return "image/jpeg";
        if (data.Length >= 16 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}
