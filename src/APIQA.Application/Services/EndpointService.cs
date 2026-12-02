using APIQA.Application.DTOs;
using APIQA.Application.Interfaces;
using APIQA.Domain.Entities;
using APIQA.Domain.Exceptions;
using AutoMapper;

namespace APIQA.Application.Services;

public class EndpointService
{
    private readonly IProjectRepository _projects;
    private readonly IApiEndpointRepository _endpoints;
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;

    public EndpointService(
        IProjectRepository projects,
        IApiEndpointRepository endpoints,
        IUnitOfWork uow,
        IMapper mapper)
    {
        _projects = projects;
        _endpoints = endpoints;
        _uow = uow;
        _mapper = mapper;
    }

    public async Task<IReadOnlyList<ApiEndpointDto>> ListAsync(Guid projectId, CancellationToken ct = default)
    {
        if (await _projects.GetByIdAsync(projectId, ct) is null)
            throw new DomainException("проект не найден");
        var list = await _endpoints.ListByProjectAsync(projectId, ct);
        return list.Select(_mapper.Map<ApiEndpointDto>).ToList();
    }

    public async Task<ApiEndpointDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _endpoints.GetByIdAsync(id, ct) ?? throw new DomainException("endpoint не найден");
        return _mapper.Map<ApiEndpointDto>(e);
    }

    public async Task<ApiEndpointDto> CreateAsync(Guid projectId, CreateEndpointRequest req, CancellationToken ct = default)
    {
        if (await _projects.GetByIdAsync(projectId, ct) is null)
            throw new DomainException("проект не найден");
        if (string.IsNullOrWhiteSpace(req.Name))
            throw new ValidationException("name обязателен");
        ApiEndpoint.EnsureUrl(req.Url);
        var ep = new ApiEndpoint
        {
            ProjectId = projectId,
            Name = req.Name.Trim(),
            Url = req.Url!.Trim(),
            Method = ApiEndpoint.NormalizeMethod(req.Method),
            Description = req.Description ?? "",
            IsActive = req.IsActive ?? true,
            CreatedAt = DateTime.UtcNow
        };
        await _endpoints.AddAsync(ep, ct);
        await _uow.SaveChangesAsync(ct);
        return _mapper.Map<ApiEndpointDto>(ep);
    }

    public async Task<ApiEndpointDto> UpdateAsync(Guid id, UpdateEndpointRequest req, CancellationToken ct = default)
    {
        var e = await _endpoints.GetByIdAsync(id, ct) ?? throw new DomainException("endpoint не найден");
        if (!string.IsNullOrWhiteSpace(req.Name)) e.Name = req.Name.Trim();
        if (!string.IsNullOrWhiteSpace(req.Url))
        {
            ApiEndpoint.EnsureUrl(req.Url);
            e.Url = req.Url.Trim();
        }
        if (req.Method is not null) e.Method = ApiEndpoint.NormalizeMethod(req.Method);
        if (req.Description is not null) e.Description = req.Description;
        if (req.IsActive is not null) e.IsActive = req.IsActive.Value;
        _endpoints.Update(e);
        await _uow.SaveChangesAsync(ct);
        return _mapper.Map<ApiEndpointDto>(e);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _endpoints.GetByIdAsync(id, ct) ?? throw new DomainException("endpoint не найден");
        _endpoints.Remove(e);
        await _uow.SaveChangesAsync(ct);
    }
}
