using Zenject;
using Chrismas_theme.Theme;

namespace Chrismas_theme.Installers;

internal class AppInstaller : Installer
{
    private readonly PluginConfig pluginConfig;

    public AppInstaller(PluginConfig pluginConfig)
    {
        this.pluginConfig = pluginConfig;
    }

    public override void InstallBindings()
    {
        Container.BindInstance(pluginConfig).AsSingle();
        Container.BindInterfacesAndSelfTo<ChristmasThemeManager>().AsSingle();
    }
}
