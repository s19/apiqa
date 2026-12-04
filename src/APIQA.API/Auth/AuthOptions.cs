namespace APIQA.API.Auth;

public class ApiKeyEntry
{
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
    public string Role { get; set; } = "viewer";
}

public class UserEntry
{
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string FullNameRu { get; set; } = "";
    public string FullNameKz { get; set; } = "";
    public string ShortNameRu { get; set; } = "";
    public string ShortNameKz { get; set; } = "";
    public string Password { get; set; } = "";
    public string Role { get; set; } = "viewer";
}

public class ApiKeyAuthOptions
{
    public bool Enabled { get; set; } = true;
    public List<ApiKeyEntry> Keys { get; set; } = new();
}

public class JwtSettings
{
    public string Issuer { get; set; } = "APIQA";
    public string Audience { get; set; } = "APIQA";
    public string Key { get; set; } = "";
    public int ExpiresMinutes { get; set; } = 480;
}
