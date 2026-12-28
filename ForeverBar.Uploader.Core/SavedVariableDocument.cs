using System.Globalization;

namespace ForeverBar.Uploader.Core;

/// <summary>Strict, non-executing reader for literal WoW SavedVariables.
/// Only selected table levels are materialized; every other value is skipped
/// syntactically. Unsupported syntax or ambiguity prevents any cleanup.</summary>
internal sealed class SavedVariableDocument(string source)
{
    internal readonly record struct Slice(int Start, int End);
    internal readonly record struct Field(string? Name, int? Index, Slice Value);
    private int _position;
    private const int MaxDepth = 100;
    private const int MaxFields = 50000;
    private char Peek => _position < source.Length ? source[_position] : '\0';
    private bool Done => _position == source.Length;

    private static InvalidDataException Invalid() => new("Unbekanntes oder mehrdeutiges SavedVariables-Format.");
    private static bool IdentifierStart(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
    private static bool IdentifierPart(char c) => IdentifierStart(c) || c is >= '0' and <= '9';

    private void Trivia()
    {
        while (!Done)
        {
            if (char.IsWhiteSpace(Peek)) { _position++; continue; }
            if (Peek != '-' || _position + 1 >= source.Length || source[_position + 1] != '-') return;
            _position += 2;
            // WoW writes line comments. Refuse long comments, rather than misread their contents.
            if (Peek == '[') throw Invalid();
            while (!Done && Peek != '\r' && Peek != '\n') _position++;
        }
    }

    private bool Take(char c)
    {
        Trivia();
        if (Done || Peek != c) return false;
        _position++;
        return true;
    }

    private void Need(char c)
    {
        if (!Take(c)) throw Invalid();
    }

    private Slice Identifier()
    {
        Trivia();
        if (!IdentifierStart(Peek)) throw Invalid();
        var start = _position++;
        while (!Done && IdentifierPart(Peek)) _position++;
        return new(start, _position);
    }

    private Slice Quoted()
    {
        var quote = Peek;
        var start = _position++;
        while (!Done)
        {
            var c = source[_position++];
            if (c == quote) return new(start, _position);
            if (c == '\\')
            {
                if (Done) throw Invalid();
                var escaped = source[_position++];
                if (escaped == '\r' && Peek == '\n') _position++;
            }
            else if (c == '\r' || c == '\n' || c == '\0') throw Invalid();
        }
        throw Invalid();
    }

    private Slice Number()
    {
        var start = _position;
        while (!Done && (Peek is >= '0' and <= '9' or '-' or '+' or '.' or 'e' or 'E')) _position++;
        if (start == _position || !double.TryParse(source.AsSpan(start, _position - start),
            NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)) throw Invalid();
        return new(start, _position);
    }

    private Slice Value(int depth)
    {
        if (depth > MaxDepth) throw Invalid();
        Trivia();
        var start = _position;
        if (Peek == '{') Table(depth + 1, null);
        else if (Peek is '"' or '\'') return Quoted();
        else if (Peek is >= '0' and <= '9' or '-' or '+' or '.') return Number();
        else if (IdentifierStart(Peek))
        {
            var word = Identifier();
            var value = source.AsSpan(word.Start, word.End - word.Start);
            if (!value.SequenceEqual("true") && !value.SequenceEqual("false") && !value.SequenceEqual("nil")) throw Invalid();
        }
        else throw Invalid();
        return new(start, _position);
    }

    private void Table(int depth, List<Field>? fields)
    {
        if (depth > MaxDepth) throw Invalid();
        Need('{');
        var implicitIndex = 0;
        while (!Take('}'))
        {
            Trivia();
            string? name = null;
            int? index = null;
            if (Take('['))
            {
                Trivia();
                if (Peek is '"' or '\'')
                {
                    var key = Quoted();
                    if (fields is not null) name = PlainString(key);
                }
                else
                {
                    var key = Number();
                    if (fields is not null)
                    {
                        if (!int.TryParse(source.AsSpan(key.Start, key.End - key.Start), NumberStyles.None,
                                CultureInfo.InvariantCulture, out var parsed) || parsed < 1) throw Invalid();
                        index = parsed;
                    }
                }
                Need(']'); Need('=');
            }
            else
            {
                var old = _position;
                if (IdentifierStart(Peek))
                {
                    var word = Identifier();
                    if (Take('='))
                    {
                        if (fields is not null) name = Text(word);
                    }
                    else { _position = old; index = ++implicitIndex; }
                }
                else index = ++implicitIndex;
            }
            var value = Value(depth);
            if (fields is not null)
            {
                if (fields.Count >= MaxFields) throw Invalid();
                fields.Add(new(name, index, value));
            }
            if (Take(',') || Take(';')) continue;
            Need('}');
            break;
        }
    }

    internal Dictionary<string, Slice> Assignments()
    {
        _position = 0;
        if (Peek == '\uFEFF') _position++;
        var result = new Dictionary<string, Slice>(StringComparer.Ordinal);
        Trivia();
        while (!Done)
        {
            var name = Text(Identifier());
            Need('=');
            var value = Value(0);
            if (!result.TryAdd(name, value)) throw Invalid();
            Take(';'); Trivia();
        }
        return result;
    }

    internal List<Field> Fields(Slice value)
    {
        _position = value.Start;
        var fields = new List<Field>();
        Table(0, fields);
        if (_position != value.End) throw Invalid();
        return fields;
    }

    internal Dictionary<string, Slice> NamedFields(Slice value)
    {
        var result = new Dictionary<string, Slice>(StringComparer.Ordinal);
        foreach (var field in Fields(value))
            if (field.Name is null || !result.TryAdd(field.Name, field.Value)) throw Invalid();
        return result;
    }

    internal Slice[] ArrayFields(Slice value)
    {
        var result = new SortedDictionary<int, Slice>();
        foreach (var field in Fields(value))
            if (field.Name is not null || field.Index is not int index || !result.TryAdd(index, field.Value)) throw Invalid();
        if (result.Keys.Where((key, index) => key != index + 1).Any()) throw Invalid();
        return result.Values.ToArray();
    }

    internal string Text(Slice value) => source[value.Start..value.End];
    internal string PlainString(Slice value)
    {
        var span = source.AsSpan(value.Start, value.End - value.Start);
        if (span.Length < 2 || span[0] is not ('"' or '\'') || span[^1] != span[0] ||
            span[1..^1].IndexOfAny('\\', '\n', '\r') >= 0) throw Invalid();
        return span[1..^1].ToString();
    }

    internal int PositiveInteger(Slice value)
    {
        if (!int.TryParse(source.AsSpan(value.Start, value.End - value.Start), NumberStyles.None,
                CultureInfo.InvariantCulture, out var number) || number < 1) throw Invalid();
        return number;
    }
}
