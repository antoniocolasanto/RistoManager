namespace RistoManager.Core.Domain;

public sealed class Supplier
{
    private Supplier()
    {
        Name = string.Empty;
    }

    private Supplier(Guid id, string name, string? contactName, string? email, string? phone, string? address, string? notes)
    {
        Id = id;
        Name = string.Empty;
        Update(name, contactName, email, phone, address, notes);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }
    public string? ContactName { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? Address { get; private set; }
    public string? Notes { get; private set; }
    public bool IsArchived { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static Supplier Create(
        string name,
        string? contactName,
        string? email,
        string? phone,
        string? address,
        string? notes)
    {
        var now = DateTimeOffset.UtcNow;
        return new Supplier(Guid.NewGuid(), name, contactName, email, phone, address, notes)
        {
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void Update(string name, string? contactName, string? email, string? phone, string? address, string? notes)
    {
        var normalizedName = Normalize(name);
        if (normalizedName.Length > 160)
        {
            throw new ArgumentException("Il nome del fornitore non può superare 160 caratteri.", nameof(name));
        }

        Name = normalizedName;
        ContactName = NormalizeOptional(contactName, 160, nameof(contactName));
        Email = NormalizeOptional(email, 320, nameof(email));
        Phone = NormalizeOptional(phone, 80, nameof(phone));
        Address = NormalizeOptional(address, 500, nameof(address));
        Notes = NormalizeOptional(notes, 2_000, nameof(notes));
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Archive()
    {
        IsArchived = true;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Restore()
    {
        IsArchived = false;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    private static string Normalize(string? value)
    {
        var result = value?.Trim();
        if (string.IsNullOrWhiteSpace(result))
        {
            throw new ArgumentException("Il nome del fornitore è obbligatorio.", nameof(value));
        }

        return result;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string parameterName)
    {
        var result = value?.Trim();
        if (string.IsNullOrEmpty(result))
        {
            return null;
        }

        if (result.Length > maxLength)
        {
            throw new ArgumentException($"Il campo {parameterName} supera {maxLength} caratteri.", parameterName);
        }

        return result;
    }
}
