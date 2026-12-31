using Raptra.Core;

namespace Raptra.Tests;

/// The order in which a Mac is asked to let Raptra in.
static class Access
{
    public static void Run(Action<string, bool, object?> check)
    {
        int[] state = [-1, -1, 0, 0];
        var asked = new List<string>();
        Gates New()
        {
            asked.Clear();
            return new([.. new[] { ("ears", true), ("words", true), ("hands", false), ("eyes", false) }.Select((x, i) => new Gates.Gate(x.Item1, x.Item2, () => state[i], () => asked.Add(x.Item1)))]);
        }
        var g = New();
        check("the first question comes by itself", g.Step() && g.At == 0 && asked is ["ears"], string.Join(",", asked));
        check("and only once", !g.Step() && !g.Step() && asked.Count == 1, asked.Count);
        state[0] = 1;
        check("after a yes the next one", g.Step() && g.At == 1 && asked is ["ears", "words"], string.Join(",", asked));
        state[1] = 0;
        check("after a no the next one, too, and the no stays a no", g.Step() && g.At == 2 && g.Left(1) && !g.Open && asked is ["ears", "words", "hands"], string.Join(",", asked));
        for (var i = 0; i < 5; i++) g.Step();
        check("a switch is waited for", g.At == 2 && asked.Count == 3 && !g.Left(2), g.At);
        state[2] = 1;
        check("and as soon as it is on it goes on", g.Step() && g.At == 3 && asked[^1] == "eyes", string.Join(",", asked));
        g.Later();
        check("later means later", g.At == -1 && g.Left(3) && !g.Open, g.At);
        state[1] = state[3] = 1;
        check("allowed in the settings afterwards counts at once", g.Step() && g.Open && !g.Left(1) && !g.Left(3), g.At);
        state[2] = 0;
        check("closed again is asked for again", g.Step() && g.At == 2 && asked.Count == 4, g.At);
        g = New();
        state = [1, 1, 0, 1];
        check("only what is missing is asked for", g.Step() && g.At == 2 && asked is ["hands"], string.Join(",", asked));
        state = [1, 1, 1, 1];
        g = New();
        check("nothing is asked when all is open", g.Step() && g.At == -1 && g.Open && asked.Count == 0, asked.Count);
    }
}
