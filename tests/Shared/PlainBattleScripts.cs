using Oxce.Core.Random;
using Oxce.Gameplay.Contracts;

namespace Oxce.TestSupport;

/// <summary>The presentation scripts of a game without any, as the drawing asks for them; a test may answer itself.</summary>
internal sealed class PlainBattleScripts : IBattlePresentationScripts, IBattleSceneScripts
{
    private readonly BattleColorPages _pages = new();
    private readonly Dictionary<(int Part, int Shade), BattlePixelColors> _colors = [];

    /// <summary>The frame of a part from the routine's: part, sprite, offset.</summary>
    public Func<int, int, int, int> Select { get; init; } = static (_, sprite, offset) => sprite + offset;

    /// <summary>The colour of a part's pixel: part, item or null for the unit, pixel, the pixel under it, shade, burn; 0 leaves what is there.</summary>
    public Func<int, int?, byte, byte, int, int, int> Color { get; init; } = static (_, _, source, _, shade, _) => (source & 15) + shade > 15 ? 15 : source + shade;

    /// <summary>A particle of a shot's vapour: the cloud, the particle's number, how it starts.</summary>
    public Func<BattleVaporCloud, int, BattleVaporParticle, BattleVaporParticle> Particle { get; init; } = static (_, _, start) => start;

    public IBattleSceneScripts Over(IBattleScriptScene scene) => this;

    public int UnitSprite(int unitId, int sprite, int offset, int part, int animationFrame, int shade) => Select(part, sprite, offset);

    public int ItemSprite(int itemId, string itemType, int sprite, int offset, int part, int animationFrame, int shade) => Select(part, sprite, offset);

    public BattlePixelColors UnitColors(int unitId, int part, int animationFrame, int shade, int burn) => Colors(part, null, shade, burn);

    public BattlePixelColors ItemColors(int itemId, string itemType, int part, int animationFrame, int shade) => Colors(part, itemId, shade, 0);

    public int MoveSound(int unitId, int phase, BattleStepSounds sounds, bool arrived, bool standing = false) => sounds.DefaultAt(phase, arrived, standing);

    public BattleVaporParticle Vapor(BattleVaporCloud cloud, int number, BattleVaporParticle start, IRandomSource random) => Particle(cloud, number, start);

    private BattlePixelColors Colors(int part, int? item, int shade, int burn)
    {
        if (!_colors.TryGetValue((part, shade), out var colors)) _colors.Add((part, shade), colors = new PartColors(this, _pages));
        ((PartColors)colors).Take(part, item, shade, burn);
        return colors;
    }

    private sealed class PartColors(PlainBattleScripts scripts, BattleColorPages pages) : BattlePixelColors(pages)
    {
        private (int Part, int? Item, int Shade, int Burn) _of;

        public void Take(int part, int? item, int shade, int burn)
        {
            if (_of != (part, item, shade, burn)) Forget();
            _of = (part, item, shade, burn);
        }

        protected override int Run(byte source, byte destination, out BattleColorInfluence influence)
        {
            influence = BattleColorInfluence.Destination;
            return scripts.Color(_of.Part, _of.Item, source, destination, _of.Shade, _of.Burn);
        }
    }
}
