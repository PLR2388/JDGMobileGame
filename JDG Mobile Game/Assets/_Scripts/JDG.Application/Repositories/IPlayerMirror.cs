using JDG.Domain.Entities;
using JDG.Domain.ValueObjects;

namespace JDG.Application.Repositories
{
    /// <summary>
    /// What a game scene shows of a player: the cards of its zones and its life points.
    /// A PlayerRepository with a mirror attached reads its players from the screen and writes them back to it,
    /// so that the abilities and the screen always agree.
    /// </summary>
    public interface IPlayerMirror
    {
        /// <summary>
        /// Builds the player as the screen shows it right now, or returns null when that side is unknown.
        /// </summary>
        Player Read(PlayerId playerId);

        /// <summary>
        /// Puts on the screen what differs between the player and the screen.
        /// </summary>
        void Write(Player player);
    }
}
