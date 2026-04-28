using Zenject;
using Chrismas_theme.Menu;

namespace Chrismas_theme.Installers;

internal class MenuInstaller : Installer
{
    public override void InstallBindings()
    {
        Container.BindInterfacesTo<SettingsMenuManager>().AsSingle();
        Container.Bind<ChristmasSettingsMenu>().AsSingle();
    }
}
