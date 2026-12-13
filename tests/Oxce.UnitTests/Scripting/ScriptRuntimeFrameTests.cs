using System.Runtime.CompilerServices;
using Oxce.Scripting.Api;
using Oxce.Scripting.Binding;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Diagnostics;
using Oxce.Scripting.Events;
using Oxce.Scripting.Runtime;
using Oxce.Scripting.Types;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.UnitTests.Scripting;

[Collection(AllocationMeasurement.Name)]
public sealed class ScriptRuntimeFrameTests
{
    [Fact]
    public void PriceParserReceivesInputsAndPreparedEventsReuseThemWithoutAllocation()
    {
        var definition = ScriptParserDefinition.FromCatalog("buyCostItem");
        var before = Compile("add cost_current cost_base; return cost_current;", definition);
        var current = Compile("add cost_current difficulty_coefficient; return cost_current;", definition);
        var after = Compile("add cost_current cost_base; return cost_current;", definition);
        var composed = ScriptEventComposer.Compose(
        [
            new(ScriptEventMutationKind.Append, "", -100, before, "price", 1),
            new(ScriptEventMutationKind.Append, "", 100, after, "price", 2),
        ]);
        Assert.True(composed.Succeeded);
        var frame = new ScriptExecutionFrame();
        frame.Prepare(before);
        frame.Prepare(current);
        frame.Prepare(after);
        ScriptRuntimeValue[] initial = [ScriptRuntimeValue.FromScalar(149)];
        ScriptRuntimeValue[] inputs = [ScriptRuntimeValue.FromScalar(199), ScriptRuntimeValue.FromScalar(75),
            ScriptRuntimeValue.FromReference(null), ScriptRuntimeValue.FromReference(null), ScriptRuntimeValue.FromReference(null)];
        ScriptRuntimeValue[] outputs = new ScriptRuntimeValue[1];
        Assert.Equal(5, current.InputCount);
        Assert.True(ScriptEventRunner.Execute(composed.Plan!, current, initial, outputs, frame, inputs: inputs).Succeeded);
        Assert.Equal(622, outputs[0].Scalar);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var succeeded = true;
        for (var i = 0; i < 100; i++)
            succeeded &= ScriptEventRunner.Execute(composed.Plan!, current, initial, outputs, frame, inputs: inputs).Succeeded;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Assert.True(succeeded);
        Assert.Equal(0, allocated);
        Assert.Throws<ArgumentException>(() => ScriptVm.ExecuteWithInputs(current, initial, inputs.AsSpan(1), outputs, frame));
    }

    [Fact]
    public void PackedProgramDoesNotRetainInstructionObjectsOrOperandCollections()
    {
        var (program, instruction, operands) = CreatePackedProgramProbe();

        Collect();

        Assert.False(instruction.IsAlive);
        Assert.False(operands.IsAlive);
        Assert.Single(program.Instructions);
        Assert.Equal(42, Assert.Single(program.Instructions[0].Operands).Scalar);
    }

    [Fact]
    public void PreparedBindingFreeScalarExecutionAllocatesNothing()
    {
        var program = Compile("set result 1; loop var i 8; add result i; end; return result;", Definition());
        var frame = new ScriptExecutionFrame();
        frame.Prepare(program);
        Span<int> initial = stackalloc int[] { 0 };
        Span<int> output = stackalloc int[1];
        Assert.True(ScriptVm.ExecuteScalar(program, initial, output, frame).Succeeded);

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var allSucceeded = true;
        for (var index = 0; index < 100; index++)
        {
            allSucceeded &= ScriptVm.ExecuteScalar(program, initial, output, frame).Succeeded;
        }
        var allocatedAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(allSucceeded);
        Assert.Equal(allocatedBefore, allocatedAfter);
        Assert.Equal(29, output[0]);
    }

    [Fact]
    public void ContextProviderCanExecuteNestedProgramInSameBoundedFrame()
    {
        var child = Compile("add result 3; return result;", Definition());
        var (outer, bindingId) = CompileUnaryBinding("nested");
        var providers = new ScriptHostBindingsBuilder();
        providers.Add(bindingId, (context, arguments) =>
        {
            Span<int> input = stackalloc int[] { arguments[0].Scalar };
            Span<int> output = stackalloc int[1];
            var nested = context.ExecuteNestedScalar(child, input, output);
            if (!nested.Succeeded)
            {
                return ScriptBindingResult.Failure(nested.DiagnosticCode ?? "nested execution failed");
            }
            arguments[0] = ScriptRuntimeValue.FromScalar(output[0]);
            return ScriptBindingResult.Success;
        });
        var frame = new ScriptExecutionFrame();
        frame.Prepare(outer);
        frame.Prepare(child, 1);
        Span<int> initial = stackalloc int[] { 4 };
        Span<int> output = stackalloc int[1];

        var outcome = ScriptVm.ExecuteScalar(outer, initial, output, frame, hostBindings: providers.Build());

        Assert.True(outcome.Succeeded);
        Assert.Equal(7, output[0]);
        Assert.Equal(0, frame.CallDepth);
    }

    [Fact]
    public void RecursionLimitAndProviderFailureDoNotCommitWritableValues()
    {
        var (program, bindingId) = CompileUnaryBinding("recurse");
        var providers = new ScriptHostBindingsBuilder();
        providers.Add(bindingId, (context, arguments) =>
        {
            arguments[0] = ScriptRuntimeValue.FromScalar(arguments[0].Scalar + 1);
            Span<int> initial = stackalloc int[] { arguments[0].Scalar };
            Span<int> output = stackalloc int[1];
            var nested = context.ExecuteNestedScalar(program, initial, output);
            return nested.Succeeded
                ? ScriptBindingResult.Success
                : ScriptBindingResult.Failure(
                    nested.FailureMessage ?? "recursion failed",
                    nested.Status,
                    nested.DiagnosticCode);
        });
        var options = new ScriptExecutionOptions { MaximumCallDepth = 2 };
        var frame = new ScriptExecutionFrame(2);
        frame.Prepare(program, 0);
        frame.Prepare(program, 1);
        Span<int> initial = stackalloc int[] { 5 };
        Span<int> output = stackalloc int[] { 99 };

        var outcome = ScriptVm.ExecuteScalar(program, initial, output, frame, options, providers.Build());

        Assert.Equal(ScriptExecutionStatus.ExecutionLimit, outcome.Status);
        Assert.Equal(ScriptDiagnosticCodes.CallDepthExceeded, outcome.DiagnosticCode);
        Assert.Contains("call depth exceeds", outcome.FailureMessage, StringComparison.Ordinal);
        Assert.Equal(99, output[0]);
        Assert.Equal(0, frame.CallDepth);
    }

    [Fact]
    public void ContextProviderReceivesTextAndCommitsReferenceOnlyAfterSuccess()
    {
        var textId = new ScriptBindingId(30_001);
        var reference = new ScriptReferenceLocation("probe", 1);
        var textCatalog = new ScriptApiCatalog(
        [
            new ScriptBindingDeclaration(
                textId,
                "observe",
                [new ScriptBindingParameter("value", new ScriptTypeRef(ScriptPrimitiveTypes.Text), false)],
                ["Probe"],
                reference),
        ]);
        var textProgram = Compile(
            "observe \"stable text\"; return result;",
            new ScriptParserDefinition("Probe", ["result"], textCatalog, ["Probe"]));
        var textProviders = new ScriptHostBindingsBuilder();
        string? observed = null;
        textProviders.Add(textId, (_, arguments) =>
        {
            observed = arguments[0].Text;
            return ScriptBindingResult.Success;
        });
        var textFrame = new ScriptExecutionFrame();
        Span<int> scalarOutput = stackalloc int[1];
        Assert.True(ScriptVm.ExecuteScalar(textProgram, [], scalarOutput, textFrame,
            hostBindings: textProviders.Build()).Succeeded);
        Assert.Equal("stable text", observed);

        var replaceId = new ScriptBindingId(30_002);
        var referenceType = new ScriptTypeRef(
            new ScriptTypeId(ScriptPrimitiveTypes.FirstCustomTypeValue),
            ScriptTypeModifier.Register | ScriptTypeModifier.Writable | ScriptTypeModifier.Reference);
        var declaration = new ScriptBindingDeclaration(
            replaceId,
            "replace",
            [new ScriptBindingParameter("value", referenceType, true)],
            ["Probe"],
            reference);
        var referenceProgram = new ScriptProgram(
            "Probe",
            [
                new ScriptInstruction(new ScriptOperationId((int)CoreScriptOperation.HostCall),
                    [ScriptOperand.Binding(replaceId.Value), ScriptOperand.Register(0)], default),
                new ScriptInstruction(new ScriptOperationId((int)CoreScriptOperation.Return),
                    [ScriptOperand.Register(0)], default),
            ],
            [referenceType],
            IntPtr.Size,
            [new ScriptRegisterDefinition("result", referenceType, 0, true)],
            [declaration]);
        var original = new object();
        var replacement = new object();
        var referenceProviders = new ScriptHostBindingsBuilder();
        referenceProviders.Add(replaceId, (_, arguments) =>
        {
            Assert.Same(original, arguments[0].Reference);
            arguments[0] = ScriptRuntimeValue.FromReference(replacement);
            return ScriptBindingResult.Success;
        });
        var runtimeFrame = new ScriptExecutionFrame();
        var initialValues = new[] { ScriptRuntimeValue.FromReference(original) };
        var outputValues = new ScriptRuntimeValue[1];

        var result = ScriptVm.Execute(referenceProgram, initialValues, outputValues, runtimeFrame,
            hostBindings: referenceProviders.Build());

        Assert.True(result.Succeeded);
        Assert.Same(replacement, outputValues[0].Reference);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void HostNullPointerEqualsScriptNullInEitherOperandOrder(bool reverse, bool nonNull)
    {
        var definition = ScriptParserDefinition.FromCatalog("detectUfoFromBase");
        var condition = reverse ? "null research" : "research null";
        var program = Compile(
            $"var ptr RuleResearch research; rules.getRuleResearch research \"TOPIC\"; " +
            $"if eq {condition}; return 1 2; end; return 3 4;", definition);
        var providers = new ScriptHostBindingsBuilder();
        providers.Add(Assert.Single(program.Bindings).Id, (_, arguments) =>
        {
            arguments[1] = ScriptRuntimeValue.FromReference(nonNull ? (object)0 : null);
            return ScriptBindingResult.Success;
        });
        var output = new ScriptRuntimeValue[2];

        var outcome = ScriptVm.ExecuteWithInputs(program, new ScriptRuntimeValue[2],
            new ScriptRuntimeValue[program.InputCount], output, new ScriptExecutionFrame(),
            hostBindings: providers.Build());

        Assert.True(outcome.Succeeded, outcome.FailureMessage);
        Assert.Equal(nonNull ? 3 : 1, output[0].Scalar);
        Assert.Equal(nonNull ? 4 : 2, output[1].Scalar);
    }

    [Fact]
    public void PackedHostCallsWithSeparatorsRetainArgumentsWhenReconstructed()
    {
        var id = new ScriptBindingId(30_003);
        var writable = new ScriptTypeRef(ScriptPrimitiveTypes.Scalar, ScriptTypeModifier.Register | ScriptTypeModifier.Writable);
        var declaration = new ScriptBindingDeclaration(id, "separated",
        [
            new("target", writable, true),
            new("separator", new ScriptTypeRef(ScriptPrimitiveTypes.Separator), false),
            new("value", new ScriptTypeRef(ScriptPrimitiveTypes.Scalar), false),
        ], ["Probe"], new("probe", 1));
        var program = Compile("separated result __ 1; return result;",
            new ScriptParserDefinition("Probe", ["result"], new ScriptApiCatalog([declaration]), ["Probe"]));
        var providers = new ScriptHostBindingsBuilder();
        providers.Add(id, (_, arguments) =>
        {
            if (arguments.Length != 2) return ScriptBindingResult.Failure("Packed call lost an argument.");
            arguments[0] = ScriptRuntimeValue.FromScalar(arguments[0].Scalar + arguments[1].Scalar);
            return ScriptBindingResult.Success;
        });
        var rebuilt = new ScriptProgram(program.ParserName, program.Instructions, program.Outputs,
            program.RegisterBytes, program.Registers, program.Bindings);
        var initial = new[] { ScriptRuntimeValue.FromScalar(10) };
        var output = new ScriptRuntimeValue[1];

        var outcome = ScriptVm.Execute(rebuilt, initial, output, new ScriptExecutionFrame(), hostBindings: providers.Build());

        Assert.True(outcome.Succeeded, outcome.FailureMessage);
        Assert.Equal(11, output[0].Scalar);
    }

    [Fact]
    public void EventFrameCommitsOnlyAfterTheCompleteChainSucceeds()
    {
        var before = Compile("add result 2; return result;", Definition());
        var current = Compile("div result 0; return result;", Definition());
        var composed = ScriptEventComposer.Compose(
        [
            new ScriptEventMutation(
                ScriptEventMutationKind.Append,
                string.Empty,
                -100,
                before,
                "probe",
                1),
        ]);
        Assert.True(composed.Succeeded);
        var frame = new ScriptExecutionFrame();
        frame.Prepare(before);
        frame.Prepare(current);
        var initial = new[] { ScriptRuntimeValue.FromScalar(3) };
        var outputs = new[] { ScriptRuntimeValue.FromScalar(99) };

        var outcome = ScriptEventRunner.Execute(composed.Plan!, current, initial, outputs, frame);

        Assert.Equal(ScriptExecutionStatus.RuntimeError, outcome.Status);
        Assert.Equal(99, outputs[0].Scalar);
    }

    [Fact]
    public void TheReferencesErrorModeKeepsWhatRanStopsTheProgramAndGoesOnWithTheChain()
    {
        // ScriptWorkerBase::executeBase logs an invalid operation (a zero divisor) and returns: what ran stays, the next program of the chain still runs.
        var before = Compile("add result 2; return result;", Definition());
        var current = Compile("add result 10; div result 0; add result 1000; return result;", Definition());
        var after = Compile("add result 5; return result;", Definition());
        var composed = ScriptEventComposer.Compose(
        [
            new ScriptEventMutation(ScriptEventMutationKind.Append, string.Empty, -100, before, "probe", 1),
            new ScriptEventMutation(ScriptEventMutationKind.Append, string.Empty, 100, after, "probe", 2),
        ]);
        var frame = new ScriptExecutionFrame();
        foreach (var program in new[] { before, current, after }) frame.Prepare(program);
        var initial = new[] { ScriptRuntimeValue.FromScalar(3) };
        var outputs = new ScriptRuntimeValue[1];
        var reference = new ScriptExecutionOptions { ContinueOnRuntimeError = true };

        var outcome = ScriptEventRunner.Execute(composed.Plan!, current, initial, outputs, frame, reference);

        // 3 + 2 before, + 10 of the program up to its divisor, + 5 after; the 1000 after the divisor never ran.
        Assert.True(outcome.Succeeded);
        Assert.Equal(20, outputs[0].Scalar);
        Assert.Equal(3, outcome.Executions);
        // The default mode still fails the chain and leaves the outputs alone.
        outputs[0] = ScriptRuntimeValue.FromScalar(99);
        Assert.Equal(ScriptExecutionStatus.RuntimeError, ScriptEventRunner.Execute(composed.Plan!, current, initial, outputs, frame).Status);
        Assert.Equal(99, outputs[0].Scalar);

        // One program alone: the outputs are what it left, and the failure is still in the outcome.
        var alone = ScriptVm.Execute(current, initial, outputs, frame, reference);
        Assert.True(alone.Succeeded);
        Assert.Equal(13, outputs[0].Scalar);
        Assert.NotNull(alone.FailureMessage);
    }

    [Fact]
    public void TheReferencesErrorModeStillFailsAProgramThatPassesTheStepBound()
    {
        var loop = Compile("loop var i 100; add result 1; end; return result;", Definition());
        var frame = new ScriptExecutionFrame();
        frame.Prepare(loop);
        var outputs = new[] { ScriptRuntimeValue.FromScalar(7) };

        var outcome = ScriptVm.Execute(loop, outputs, outputs, frame, new ScriptExecutionOptions { ContinueOnRuntimeError = true, MaximumSteps = 5 });

        Assert.Equal(ScriptExecutionStatus.ExecutionLimit, outcome.Status);
        Assert.Equal(7, outputs[0].Scalar);
    }

    [Fact]
    public void PreparedEventSoakAllocatesNothingAndRemainsStable()
    {
        var before = Compile("add result 2; return result;", Definition());
        var current = Compile("mul result 3; return result;", Definition());
        var composed = ScriptEventComposer.Compose(
        [
            new ScriptEventMutation(
                ScriptEventMutationKind.Append, string.Empty, -100, before, "probe", 1),
        ]);
        Assert.True(composed.Succeeded);
        var frame = new ScriptExecutionFrame();
        frame.Prepare(before);
        frame.Prepare(current);
        var initial = new[] { ScriptRuntimeValue.FromScalar(4) };
        var outputs = new ScriptRuntimeValue[1];
        Assert.True(ScriptEventRunner.Execute(composed.Plan!, current, initial, outputs, frame).Succeeded);

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var allSucceeded = true;
        for (var index = 0; index < 10_000; index++)
            allSucceeded &= ScriptEventRunner.Execute(composed.Plan!, current, initial, outputs, frame).Succeeded;
        var allocatedAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(allSucceeded);
        Assert.Equal(18, outputs[0].Scalar);
        Assert.Equal(allocatedBefore, allocatedAfter);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (ScriptProgram Program, WeakReference Instruction, WeakReference Operands) CreatePackedProgramProbe()
    {
        var instruction = new ScriptInstruction(
            new ScriptOperationId((int)CoreScriptOperation.Set),
            [ScriptOperand.IntegerValue(42)],
            default);
        var weak = new WeakReference(instruction);
        var operands = new WeakReference(instruction.Operands);
        return (new ScriptProgram("Probe", [instruction], [], 4), weak, operands);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static (ScriptProgram Program, ScriptBindingId BindingId) CompileUnaryBinding(string name)
    {
        var id = new ScriptBindingId(31_000 + name.Length);
        var writable = new ScriptTypeRef(
            ScriptPrimitiveTypes.Scalar,
            ScriptTypeModifier.Register | ScriptTypeModifier.Writable);
        var declaration = new ScriptBindingDeclaration(
            id,
            name,
            [new ScriptBindingParameter("target", writable, true)],
            ["Probe"],
            new ScriptReferenceLocation("probe", 1));
        var catalog = new ScriptApiCatalog([declaration]);
        return (Compile($"{name} result; return result;",
            new ScriptParserDefinition("Probe", ["result"], catalog, ["Probe"])), id);
    }

    private static ScriptParserDefinition Definition() => new("Probe", ["result"]);

    private static ScriptProgram Compile(string source, ScriptParserDefinition definition)
    {
        var compiled = ScriptCompiler.Compile(source, definition);
        Assert.True(compiled.Succeeded, string.Join(Environment.NewLine,
            compiled.Diagnostics.Select(static diagnostic => diagnostic.Message)));
        return compiled.Program!;
    }
}
