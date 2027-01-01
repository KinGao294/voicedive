using System.Security.Cryptography;
using System.Text.Json;

namespace VoiceDive;

/// <summary>Keep the selection, addresses and secrets together. OpenRouter stays in Credential Manager.</summary>
sealed class Profiles
{
    sealed record Saved(ApiProfile[] Items, Guid? Active);
    readonly string path;
    readonly Link link;
    Saved saved = new([], null);
    public IReadOnlyList<ApiProfile> Items => saved.Items;
    public Guid? Active => saved.Active;
    public bool Unreadable { get; }

    public Profiles(string folder, Link link)
    {
        this.link = link;
        path = Path.Combine(folder, "models.dat");
        try
        {
            var data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            var s = JsonSerializer.Deserialize<Saved>(data) ?? throw new JsonException();
            if (s.Items == null || s.Items.Any(p => p == null) || s.Items.DistinctBy(p => p.Id).Count() != s.Items.Length) throw new JsonException();
            var active = s.Items.FirstOrDefault(p => p.Id == s.Active);
            if (s.Active != active?.Id) throw new JsonException();
            saved = s; link.Choose(active);
        }
        catch (FileNotFoundException) { } // first run, use OpenRouter
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or ArgumentException)
        {
            Unreadable = true; link.Unavailable();
        }
    }

    public bool Choose(ApiProfile? p) => Store(saved.Items, p?.Id);
    public bool Save(ApiProfile p) => Store([.. Items.Where(x => x.Id != p.Id), p], p.Id);
    public bool Remove(ApiProfile p) => Store([.. Items.Where(x => x.Id != p.Id)], Active == p.Id ? null : Active);

    bool Store(ApiProfile[] items, Guid? id)
    {
        if (Unreadable || !link.CanSwitch) return false;
        var next = new Saved(items, id);
        try
        {
            var data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(next), null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path + ".tmp", data);
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { return false; }
        saved = next; link.Choose(items.FirstOrDefault(p => p.Id == id));
        return true;
    }
}
