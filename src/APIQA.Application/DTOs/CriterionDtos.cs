namespace APIQA.Application.DTOs;

public record CriterionDto(string Key, bool Visible, double Weight);
public record UpdateCriterionRequest(bool Visible);
