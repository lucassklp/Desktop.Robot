using Xunit;

namespace RobotTestApp;

[CollectionDefinition(Name)]
public sealed class AvaloniaTestCollection : ICollectionFixture<AvaloniaFixture>
{
    public const string Name = "Avalonia UI";
}
