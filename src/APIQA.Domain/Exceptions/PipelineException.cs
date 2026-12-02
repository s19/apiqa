namespace APIQA.Domain.Exceptions;

public class PipelineException : DomainException
{
    public int StatusCode { get; }
    public string BuildResult { get; } = "ERROR";

    public PipelineException(string message, int statusCode, string buildResult = "ERROR")
        : base(message)
    {
        StatusCode = statusCode;
        BuildResult = buildResult;
    }
}
