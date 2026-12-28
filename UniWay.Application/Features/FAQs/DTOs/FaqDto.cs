namespace UniWay.Application.Features.FAQs.DTOs;

/// <summary>
/// Admin FAQ response DTO exposing only relevant FAQ fields without unnecessary internal metadata.
/// </summary>
public sealed class FaqDto
{
    public string FaqId { get; set; } = string.Empty;

    public string Question { get; set; } = string.Empty;

    public string Answer { get; set; } = string.Empty;

    public bool IsPublished { get; set; }
}
