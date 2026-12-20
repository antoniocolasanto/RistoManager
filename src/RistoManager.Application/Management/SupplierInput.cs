namespace RistoManager.Application.Management;

public sealed record SupplierInput(
    Guid? Id,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    string? Address,
    string? Notes);
