using Avalonia;
using Avalonia.Themes.Fluent;

namespace RobotTestApp;

public class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
    }
}
