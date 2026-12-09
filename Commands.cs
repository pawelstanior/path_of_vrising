using System.ComponentModel;
using VampireCommandFramework;

namespace PathOfVrising;

public class Commands
{
    [Command("pov", description: "Sprawdza dzialanie moda.", adminOnly: false)]
    public void Ping(ICommandContext ctx)
    {
        ctx.Reply("Path of Vrising działa");
    }
}