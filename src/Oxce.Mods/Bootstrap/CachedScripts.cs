using Oxce.Core.Diagnostics;
using Oxce.Mods.Rulesets.Content;
using Oxce.Scripting.Api;
using Oxce.Scripting.Binding;
using Oxce.Scripting.Compilation;
using Oxce.Scripting.Types;

namespace Oxce.Mods.Bootstrap;

/// <summary>The compiled scripts, with each binding's declaration once: large mods call the same few hundred bindings from thousands of scripts.</summary>
internal sealed record CachedScripts(IReadOnlyList<ScriptBindingDeclaration> Bindings, IReadOnlyList<CachedScript> Scripts)
{
    public static CachedScripts Capture(IReadOnlyList<ContentScriptArtifact> scripts)
    {
        var bindings = new CachedScriptBindings();
        var captured = scripts.Select(script => new CachedScript(script.Scope, script.OwnerSection, script.OwnerId, script.ParserName, script.SourcePath,
            script.SourceLine, CachedScriptProgram.Capture(script.Program, bindings))).ToArray();
        return new CachedScripts(bindings.Declarations, captured);
    }

    public IReadOnlyList<ContentScriptArtifact> Restore() => Array.AsReadOnly(Scripts.Select(script => new ContentScriptArtifact(script.Scope,
        script.OwnerSection, script.OwnerId, script.ParserName, script.SourcePath, script.SourceLine, script.Program.Restore(Bindings))).ToArray());
}

internal sealed record CachedScript(
    ContentScriptScope Scope,
    string OwnerSection,
    string OwnerId,
    string ParserName,
    string SourcePath,
    int SourceLine,
    CachedScriptProgram Program);

internal sealed record CachedScriptEvent(string Name, int Offset, CachedScriptProgram Program);

/// <summary>The declarations met so far and each one's place among them.</summary>
internal sealed class CachedScriptBindings
{
    private readonly List<ScriptBindingDeclaration> _declarations = [];
    private readonly Dictionary<ScriptBindingDeclaration, int> _indexes = new(ReferenceEqualityComparer.Instance);

    public IReadOnlyList<ScriptBindingDeclaration> Declarations => _declarations;

    public int IndexOf(ScriptBindingDeclaration declaration)
    {
        if (_indexes.TryGetValue(declaration, out var index)) return index;
        _indexes.Add(declaration, _declarations.Count);
        _declarations.Add(declaration);
        return _declarations.Count - 1;
    }
}

/// <summary>
/// A program with its instructions as one list of numbers: for each the operation, the operands' count, the source's place in
/// <paramref name="Texts"/>, the span's six numbers, and each operand's kind and number, which for a text is its place in <paramref name="Texts"/>.
/// </summary>
internal sealed record CachedScriptProgram(
    string ParserName,
    IReadOnlyList<int> Code,
    IReadOnlyList<string> Texts,
    IReadOnlyList<ScriptTypeRef> Outputs,
    int RegisterBytes,
    IReadOnlyList<ScriptRegisterDefinition> Registers,
    IReadOnlyList<int> Bindings)
{
    private const int InstructionHead = 9;

    public static CachedScriptProgram Capture(ScriptProgram program, CachedScriptBindings bindings)
    {
        var instructions = program.Instructions;
        var code = new List<int>(instructions.Count * 14);
        var texts = new List<string>();
        foreach (var instruction in instructions)
        {
            var (source, start, end) = instruction.Source;
            code.AddRange([instruction.Operation.Value, instruction.Operands.Count, TextIndex(source),
                start.Line, start.Column, checked((int)start.Offset), end.Line, end.Column, checked((int)end.Offset)]);
            foreach (var operand in instruction.Operands)
            {
                code.Add((int)operand.Kind);
                code.Add(operand.Text is { } text ? TextIndex(text) : operand.Scalar);
            }
        }
        return new CachedScriptProgram(program.ParserName, code, texts, program.Outputs, program.RegisterBytes, program.Registers,
            program.Bindings.Select(bindings.IndexOf).ToArray());

        int TextIndex(string text)
        {
            var index = texts.IndexOf(text);
            if (index >= 0) return index;
            texts.Add(text);
            return texts.Count - 1;
        }
    }

    public ScriptProgram Restore(IReadOnlyList<ScriptBindingDeclaration> declarations)
    {
        var instructions = new List<ScriptInstruction>();
        for (var at = 0; at < Code.Count;)
        {
            var operands = new ScriptOperand[Code[at + 1]];
            var instruction = new ScriptInstruction(new ScriptOperationId(Code[at]), Operands(at + InstructionHead, operands),
                new SourceSpan(Texts[Code[at + 2]], new SourcePosition(Code[at + 3], Code[at + 4], Code[at + 5]),
                    new SourcePosition(Code[at + 6], Code[at + 7], Code[at + 8])));
            instructions.Add(instruction);
            at += InstructionHead + operands.Length * 2;
        }
        return new ScriptProgram(ParserName, instructions, Outputs, RegisterBytes, Registers, Bindings.Select(index => declarations[index]));
    }

    private ScriptOperand[] Operands(int at, ScriptOperand[] operands)
    {
        for (var index = 0; index < operands.Length; index++)
        {
            var (kind, value) = ((ScriptOperandKind)Code[at + index * 2], Code[at + index * 2 + 1]);
            operands[index] = kind switch
            {
                ScriptOperandKind.Register => ScriptOperand.Register(value),
                ScriptOperandKind.Scalar => ScriptOperand.IntegerValue(value),
                ScriptOperandKind.Text => ScriptOperand.TextValue(Texts[value]),
                ScriptOperandKind.Label => ScriptOperand.Label(value),
                ScriptOperandKind.Binding => ScriptOperand.Binding(value),
                _ => throw new InvalidDataException($"Unknown script operand kind '{kind}'."),
            };
        }
        return operands;
    }
}
