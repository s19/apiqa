namespace APIQA.Application.Interfaces;

public interface ISecretProtector
{
    string Protect(string? value);
    string Unprotect(string? value);
}
