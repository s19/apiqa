namespace APIQA.Application.DTOs;

public record ApiEndpointDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string Url,
    string Method,
    string Description,
    string EffectiveUrl,
    bool IsActive,
    DateTime CreatedAt);

public record CreateEndpointRequest(
    string? Name,
    string? Url,
    string? Method,
    string? Description,
    bool? IsActive);

public record UpdateEndpointRequest(
    string? Name,
    string? Url,
    string? Method,
    string? Description,
    bool? IsActive);
