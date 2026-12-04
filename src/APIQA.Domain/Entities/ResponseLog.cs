namespace APIQA.Domain.Entities;

public class ResponseLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Guid? RunId { get; set; }
    public string Message { get; set; } = "";
    public string? Body { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
