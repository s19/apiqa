namespace APIQA.Domain.Exceptions;

public class DomainException : Exception
{
    public string? Log { get; }

    public DomainException(string message, string? log = null) : base(message) => Log = log;
}
