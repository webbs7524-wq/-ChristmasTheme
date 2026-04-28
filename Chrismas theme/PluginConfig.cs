using System.Runtime.CompilerServices;
using IPA.Config.Stores;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]

namespace Chrismas_theme;

internal class PluginConfig
{
    public virtual bool EnableCustomLogo { get; set; } = true;

    public virtual bool EnableMenuMusic { get; set; } = true;

    public virtual bool EnableSnowflakes { get; set; } = true;

    public virtual bool EnableWhiteEnvironment { get; set; } = true;

    public virtual bool EnableSnowPiles { get; set; } = true;
}
