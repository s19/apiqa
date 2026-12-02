using APIQA.Application.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace APIQA.Infrastructure.Security;

public class DataProtectionSecretProtector : ISecretProtector
{
    private readonly IDataProtector _protector;
    public DataProtectionSecretProtector(IDataProtectionProvider provider) =>
        _protector = provider.CreateProtector("APIQA.TargetAuth");

    public string Protect(string? value) =>
        string.IsNullOrEmpty(value) ? "" : _protector.Protect(value);

    public string Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        try { return _protector.Unprotect(value); }
        catch { return ""; }
    }
}
