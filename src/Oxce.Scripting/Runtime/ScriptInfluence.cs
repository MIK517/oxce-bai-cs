using Oxce.Scripting.Api;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Types;

namespace Oxce.Scripting.Runtime;

/// <summary>
/// Follows some marked inputs and bindings through the runs of a chain of programs and says which of them the answer depended on, so that a caller may keep an answer while only the others change.
/// A register written from a marked one is marked; a condition, a divisor or a binding's argument that is marked marks the whole answer, as another value could take the run another way.
/// An answer without a mark is therefore the same for every value of the marked input. A mark is one bit of a byte.
/// </summary>
/// <remarks>Give it to a frame (<see cref="ScriptExecutionFrame.Influence"/>), call <see cref="Start"/> and run the programs in their order. It allocates nothing after it is made.</remarks>
public sealed class ScriptInfluence
{
    private const int PositionRegisters = 3;

    private readonly (ScriptProgram Program, (int Register, byte Mark)[] Inputs, Binding[] Bindings)[] _programs;
    /// <summary>A binding as a call follows it: the mark of its answer, and its parameters without the separators, one for each operand.</summary>
    private sealed record Binding(byte Mark, (bool Writable, bool IsPosition)[] Parameters);

    private readonly byte[] _registers;
    private readonly byte[] _outputs = new byte[ScriptLimits.MaximumOutputs];
    private readonly byte[] _returned = new byte[ScriptLimits.MaximumOutputs];
    private ScriptProgram? _program;
    private Binding[] _bindings = [];
    private int _entered;
    private byte _control;

    /// <param name="programs">The chain; each takes the outputs of the one before.</param>
    /// <param name="ofInput">The mark of an input register by its name, 0 for none.</param>
    /// <param name="ofBinding">The mark of what a binding answers, by its name.</param>
    public ScriptInfluence(IReadOnlyList<ScriptProgram> programs, Func<string, byte> ofInput, Func<string, byte> ofBinding)
    {
        ArgumentNullException.ThrowIfNull(programs);
        ArgumentNullException.ThrowIfNull(ofInput);
        ArgumentNullException.ThrowIfNull(ofBinding);
        _programs = [.. programs.Select(program => (program,
            program.Registers.Where(static register => register.IsInput).Select(register => (register.Offset / sizeof(int), ofInput(register.Name))).Where(static input => input.Item2 != 0).ToArray(),
            program.Bindings.Select(binding => new Binding(ofBinding(binding.Name), binding.Parameters.Where(static parameter => parameter.Type.Id != ScriptPrimitiveTypes.Separator)
                .Select(static parameter => (parameter.Writable, ScriptVm.IsPosition(parameter.Type))).ToArray())).ToArray()))];
        _registers = new byte[programs.Count == 0 ? 0 : programs.Max(static program => program.RegisterSlotCount)];
    }

    /// <summary>The marks of all that the answer of the chain depended on.</summary>
    public byte Answer
    {
        get
        {
            var marks = _control;
            foreach (var output in _outputs) marks |= output;
            return marks;
        }
    }

    /// <summary>Before the first program of a run.</summary>
    public void Start()
    {
        (_entered, _control) = (0, 0);
        Array.Clear(_outputs);
    }

    internal void Enter(ScriptProgram program)
    {
        if (_entered >= _programs.Length || !ReferenceEquals(_programs[_entered].Program, program)) throw new InvalidOperationException("The programs do not run in the order they were given.");
        var (_, inputs, bindings) = _programs[_entered++];
        (_program, _bindings) = (program, bindings);
        Array.Clear(_registers);
        foreach (var (register, mark) in inputs) _registers[register] = mark;
        for (var index = 0; index < program.OutputRegisters.Length; index++)
        {
            var output = program.OutputRegisters[index];
            SetMark(output.Offset, _outputs[index], ScriptVm.IsPosition(output.Type));
        }
    }

    internal void Leave()
    {
        var outputs = _program!.OutputRegisters;
        for (var index = 0; index < outputs.Length; index++) _outputs[index] = MarkAt(outputs[index].Offset, ScriptVm.IsPosition(outputs[index].Type));
    }

    /// <summary>A comparison that was made: the way that the run takes depends on both sides.</summary>
    internal void Compared(ScriptOperand left, ScriptOperand right) => _control |= (byte)(MarkOf(left) | MarkOf(right));

    /// <summary>An instruction that is about to run.</summary>
    internal void Follow(CoreScriptOperation operation, ReadOnlySpan<ScriptOperand> operands)
    {
        switch (operation)
        {
            case CoreScriptOperation.Exit or CoreScriptOperation.Jump or CoreScriptOperation.BranchCondition:
                return;
            case CoreScriptOperation.Return:
                // The values are read before the first is written.
                for (var index = 0; index < operands.Length; index++) _returned[index] = MarkOf(operands[index]);
                for (var index = 0; index < operands.Length; index++) SetMark(_program!.OutputRegisters[index].Offset, _returned[index]);
                return;
            case CoreScriptOperation.Set or CoreScriptOperation.GetColor or CoreScriptOperation.GetShade:
                SetMark(operands[0].Scalar, MarkOf(operands[1]));
                return;
            case CoreScriptOperation.Clear:
                SetMark(operands[0].Scalar, 0);
                return;
            case CoreScriptOperation.Swap:
                var (left, right) = (MarkOf(operands[0]), MarkOf(operands[1]));
                SetMark(operands[0].Scalar, right);
                SetMark(operands[1].Scalar, left);
                return;
            case CoreScriptOperation.HostCall:
                Call(operands);
                return;
        }
        byte all = 0;
        foreach (var operand in operands) all |= MarkOf(operand);
        SetMark(operands[0].Scalar, all);
        // A divisor or a period of another value may end the program.
        _control |= operation switch
        {
            CoreScriptOperation.Divide or CoreScriptOperation.Modulo => MarkOf(operands[1]),
            CoreScriptOperation.MultiplyDivide => MarkOf(operands[2]),
            CoreScriptOperation.OffsetModulo => MarkOf(operands[3]),
            >= CoreScriptOperation.WaveRectangle and <= CoreScriptOperation.WaveCosine => MarkOf(operands[1]),
            _ => 0,
        };
    }

    private void Call(ReadOnlySpan<ScriptOperand> operands)
    {
        var binding = _bindings[operands[0].Scalar];
        byte arguments = 0;
        for (var index = 0; index < binding.Parameters.Length; index++)
        {
            var operand = operands[index + 1];
            if (operand.Kind == ScriptOperandKind.Register) arguments |= MarkAt(operand.Scalar, binding.Parameters[index].IsPosition);
        }
        // With another argument the binding may fail.
        _control |= arguments;
        for (var index = 0; index < binding.Parameters.Length; index++)
        {
            var operand = operands[index + 1];
            if (binding.Parameters[index].Writable && operand.Kind == ScriptOperandKind.Register) SetMark(operand.Scalar, (byte)(arguments | binding.Mark), binding.Parameters[index].IsPosition);
        }
    }

    private byte MarkOf(ScriptOperand operand) => operand.Kind == ScriptOperandKind.Register ? _registers[operand.Scalar / sizeof(int)] : (byte)0;

    private byte MarkAt(int offset, bool position)
    {
        var first = offset / sizeof(int);
        return position ? (byte)(_registers[first] | _registers[first + 1] | _registers[first + 2]) : _registers[first];
    }

    private void SetMark(int offset, byte mark, bool position = false) => _registers.AsSpan(offset / sizeof(int), position ? PositionRegisters : 1).Fill(mark);
}
