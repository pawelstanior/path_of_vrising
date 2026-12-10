using VampireCommandFramework;

namespace PathOfVrising;

public class Commands
{
    [Command("pov-level", description: "Ustawia poziom wampira.", adminOnly: false)]
    public void SetLevel(ChatCommandContext ctx, int level)
    {
        if (level < 0)
        {
            ctx.Reply("Poziom nie może być ujemny.");
            return;
        }

        Progression.ServerProgression.SetLevel(ctx, level);
    }

    [Command("pov-reset", description: "Resetuje poziom wampira do zera.", adminOnly: false)]
    public void ResetLevel(ChatCommandContext ctx)
    {
        SetLevel(ctx, 0);
    }
}
