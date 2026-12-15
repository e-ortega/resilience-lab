using System.ComponentModel.DataAnnotations;

namespace Caller.Api.Downstream;

/// <summary>Configuración del Downstream, sección <c>Downstream</c> de appsettings.json.</summary>
public sealed class DownstreamOptions
{
    public const string SectionName = "Downstream";

    [Required, Url]
    public string BaseUrl { get; set; } = string.Empty;
}
