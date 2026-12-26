using Oxce.Scripting.Compilation;
using Oxce.Scripting.Runtime;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Scripting;

[Collection(AllocationMeasurement.Name)]
public sealed class ScriptInfluenceTests
{
    private const byte Frame = 1, Below = 2, Asked = 4;

    /// <summary>The programs run with <c>anim_frame</c> 5, <c>old_pixel</c> 20, <c>shade</c> 3 and a pixel of 33.</summary>
    [Theory]
    [InlineData(0, 33, "return new_pixel;")]
    [InlineData(0, 36, "add new_pixel shade; return new_pixel;")]
    [InlineData(Frame, 38, "add new_pixel anim_frame; return new_pixel;")]
    [InlineData(Frame | Below, 25, "set new_pixel old_pixel; add new_pixel anim_frame; return new_pixel;")]
    // A value that is written over, or never used, leaves nothing.
    [InlineData(0, 33, "var int a; set a anim_frame; return new_pixel;")]
    [InlineData(0, 7, "var int a; set a anim_frame; set a 7; return a;")]
    [InlineData(0, 0, "var int a; set a anim_frame; clear a; return a;")]
    [InlineData(0, 33, "var int a; set a anim_frame; swap a new_pixel; return a;")]
    [InlineData(Frame, 5, "var int a; set a anim_frame; swap a new_pixel; return new_pixel;")]
    // A condition is followed as far as it is worked out.
    [InlineData(Frame, 33, "if eq anim_frame 9; return 1; end; return new_pixel;")]
    [InlineData(0, 33, "if and eq shade 9 eq anim_frame 5; return 1; end; return new_pixel;")]
    [InlineData(Frame, 1, "if and eq shade 3 eq anim_frame 5; return 1; end; return new_pixel;")]
    [InlineData(0, 1, "if or eq shade 3 eq anim_frame 5; return 1; end; return new_pixel;")]
    // A divisor could be 0, which ends the program.
    [InlineData(Frame, 33, "var int a 40; div a anim_frame; return new_pixel;")]
    [InlineData(Frame, 33, "var int a 40; mod a anim_frame; return new_pixel;")]
    [InlineData(Frame, 33, "var int a 40; muldiv a 2 anim_frame; return new_pixel;")]
    [InlineData(0, 33, "var int a 40; muldiv a anim_frame 2; return new_pixel;")]
    [InlineData(Frame, 1, "var int a; set a anim_frame; get_shade new_pixel a; set_shade new_pixel 1; return new_pixel;")]
    public void AnAnswersMarksAreWhatItDependedOn(byte marks, int answer, string source) => Assert.Equal((marks, answer), Run([source]));

    [Fact]
    public void TheMarksGoThroughAChainOfProgramsAndStartAnew()
    {
        const string Adds = "add new_pixel anim_frame; return new_pixel;", Plain = "add new_pixel 1; return new_pixel;", Drops = "return 4;", Looks = "if eq old_pixel 1; return 2; end; return new_pixel;";
        Assert.Equal((Frame, 39), Run([Adds, Plain]));
        Assert.Equal((0, 4), Run([Adds, Drops]));
        Assert.Equal((Below, 4), Run([Looks, Drops]));
        Assert.Equal((Frame | Below, 38), Run([Looks, Adds]));

        var definition = ScriptParserDefinition.FromCatalog("recolorUnitSprite");
        var program = ScriptCompiler.Compile(Adds, definition).Program!;
        var influence = new ScriptInfluence([program], static _ => 0, static _ => 0);
        influence.Start();
        var frame = new ScriptExecutionFrame { Influence = influence };
        frame.Prepare(program);
        Execute(program, new ScriptRuntimeValue[1], frame);
        Assert.Equal(0, influence.Answer);
        Assert.Throws<InvalidOperationException>(() => Execute(program, new ScriptRuntimeValue[1], frame));
    }

    [Theory]
    [InlineData(Asked, "unit.getHealth a; return a;")]
    [InlineData(0, "unit.getHealth a; return new_pixel;")]
    [InlineData(0, "unit.getHealthMax a; return a;")]
    // With another argument a binding could answer something else, or fail.
    [InlineData(Frame, "var Position p; set p 1 anim_frame 2; p.getX a; return new_pixel;")]
    // A place is three numbers, each of which has the mark.
    [InlineData(Asked, "var Position p; unit.getPosition p; p.getZ a; return a;")]
    [InlineData(Frame, "var Position p; set p 1 anim_frame 2; p.getX a; return a;")]
    public void ABindingsAnswerHasItsOwnMarkAndThoseOfItsArguments(byte marks, string source)
    {
        var definition = ScriptParserDefinition.FromCatalog("recolorUnitSprite");
        var compiled = ScriptCompiler.Compile("var int a; " + source, definition);
        Assert.True(compiled.Succeeded, string.Join('\n', compiled.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        var program = compiled.Program!;
        var providers = new ScriptHostBindingsBuilder();
        foreach (var binding in program.Bindings) providers.Add(binding.Id, static (ScriptBindingContext _, Span<ScriptRuntimeValue> _) => ScriptBindingResult.Success);
        var influence = new ScriptInfluence([program], static input => input == "anim_frame" ? Frame : (byte)0, static binding => binding is "BattleUnit.getHealth" or "BattleUnit.getPosition" ? Asked : (byte)0);
        var frame = new ScriptExecutionFrame { Influence = influence };
        frame.Prepare(program);
        var inputs = Inputs(program);
        var (outputs, bindings) = (new ScriptRuntimeValue[1], providers.Build());
        var succeeded = true;
        long before = 0;
        for (var run = 0; run < 200; run++)
        {
            if (run == 100) before = GC.GetAllocatedBytesForCurrentThread();
            influence.Start();
            succeeded &= ScriptVm.ExecuteWithInputs(program, outputs, inputs, outputs, frame, hostBindings: bindings).Succeeded;
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(succeeded);
        Assert.Equal(marks, influence.Answer);
    }

    private static (byte Marks, int Answer) Run(string[] sources)
    {
        var definition = ScriptParserDefinition.FromCatalog("recolorUnitSprite");
        var programs = sources.Select(source =>
        {
            var compiled = ScriptCompiler.Compile(source, definition);
            Assert.True(compiled.Succeeded, string.Join('\n', compiled.Diagnostics.Select(static diagnostic => diagnostic.Message)));
            return compiled.Program!;
        }).ToArray();
        var influence = new ScriptInfluence(programs, static input => input switch { "anim_frame" => Frame, "old_pixel" => Below, _ => 0 }, static _ => 0);
        var frame = new ScriptExecutionFrame { Influence = influence };
        foreach (var program in programs) frame.Prepare(program);
        var outputs = new ScriptRuntimeValue[1];
        // The second run is not marked by the first.
        for (var run = 0; run < 2; run++)
        {
            influence.Start();
            outputs[0] = ScriptRuntimeValue.FromScalar(33);
            foreach (var program in programs) Execute(program, outputs, frame);
        }
        return (influence.Answer, outputs[0].Scalar);
    }

    private static void Execute(ScriptProgram program, ScriptRuntimeValue[] outputs, ScriptExecutionFrame frame) =>
        Assert.True(ScriptVm.ExecuteWithInputs(program, outputs, Inputs(program), outputs, frame).Succeeded);

    private static ScriptRuntimeValue[] Inputs(ScriptProgram program) => [.. program.Registers.Where(static register => register.IsInput)
            .Select(static register => ScriptRuntimeValue.FromScalar(register.Name switch { "old_pixel" => 20, "anim_frame" => 5, "shade" => 3, _ => 0 }))];
}
