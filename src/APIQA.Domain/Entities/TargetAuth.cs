namespace APIQA.Domain.Entities;

public class TargetAuth
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public string? Username { get; set; }
    public string? PasswordProtected { get; set; }
    public string? StaticTokenProtected { get; set; }
    public string LoginPath { get; set; } = "";
    public string UsernameField { get; set; } = "username";
    public string PasswordField { get; set; } = "password";
    public string TokenField { get; set; } = "token";
    public string TokenHeader { get; set; } = "Authorization";
    public string TokenScheme { get; set; } = "Bearer";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Project? Project { get; set; }
}
