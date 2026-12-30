using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>
/// Whom the game itself has walking behind Link (Zelda, the old man, Kiki, the purple chest...), as he is there now: <see cref="PlayerCharacter.FollowerNow"/>.
/// </summary>
/// <param name="Who">Who it is.</param>
/// <param name="X">His place along x, world pixels, as Link's own.</param>
/// <param name="Y">His place along y, world pixels, as Link's own: his feet are 24 pixels lower.</param>
/// <param name="Facing">Which way he looks.</param>
/// <param name="IsLeft">Link has put him down or left him behind (the super bomb, the chest, the old man who waits): he does not walk along.</param>
public sealed record FollowerPlace(Follower Who, int X, int Y, Facing Facing, bool IsLeft)
{
    // null: nobody, or one who is only heard
    internal static FollowerPlace Now
    {
        get
        {
            var who = (Follower)follower_indicator;
            if (who is Follower.None or Follower.UncleMessage or Follower.PedestalMessage || tagalong_var5 != 0)
                return null;
            int k = tagalong_var2 < 20 ? tagalong_var2 : 0;
            return new FollowerPlace(who, Get_tagalong_x_lo(k) | Get_tagalong_x_hi(k) << 8, Get_tagalong_y_lo(k) | Get_tagalong_y_hi(k) << 8,
                (Facing)(Get_tagalong_layerbits(k) & 3), follower_dropped != 0);
        }
    }
}
