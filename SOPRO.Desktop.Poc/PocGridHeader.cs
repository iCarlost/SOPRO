namespace Sopro.DesktopPoc;

internal sealed class PocGridHeader(string text, string columnIdentity)
{
    internal string ColumnIdentity { get; } = columnIdentity;

    public override string ToString() => text;
}
