namespace EstokDemo.API.Options;

public class CorsOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = Array.Empty<string>();
    public bool AllowAnyHeader { get; set; } = false;
    public bool AllowAnyMethod { get; set; } = false;
    public bool AllowCredentials { get; set; } = false;
}

