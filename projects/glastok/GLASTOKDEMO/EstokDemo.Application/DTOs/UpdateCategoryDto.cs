using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Application.DTOs;

public class UpdateCategoryDto
{
    [Required]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }
}

