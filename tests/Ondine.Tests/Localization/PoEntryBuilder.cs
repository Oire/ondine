using System.Text;

namespace Oire.Ondine.Tests.Localization;

/// <summary>Collects one entry's keywords and strings while <see cref="PoCatalog"/> walks its lines.</summary>
internal sealed class PoEntryBuilder {
    private readonly StringBuilder _msgId = new();
    private readonly StringBuilder _msgIdPlural = new();
    private readonly SortedDictionary<int, StringBuilder> _msgStrs = [];
    private StringBuilder? _context;
    private StringBuilder? _current;
    private bool _hasPlural;
    private int _line;

    public bool HasMsgId { get; private set; }

    public bool IsObsolete { get; set; }

    public bool IsFuzzy { get; set; }

    public bool HasTranslation => _msgStrs.Count > 0;

    /// <summary>Whether this is the header: an empty <c>msgid</c> with no context.</summary>
    public bool IsHeader => HasMsgId && _msgId.Length == 0 && _context is null;

    /// <summary>The first translation, which for the header entry is the header itself.</summary>
    public string HeaderText => _msgStrs.TryGetValue(0, out var text) ? text.ToString() : String.Empty;

    public void Start(string keyword, int? form, int line) {
        switch (keyword) {
            case "msgctxt":
                _context = new StringBuilder();
                _current = _context;
                break;
            case "msgid":
                HasMsgId = true;
                _line = line;
                _current = _msgId;
                break;
            case "msgid_plural":
                _hasPlural = true;
                _current = _msgIdPlural;
                break;
            default:
                _current = new StringBuilder();
                _msgStrs[form ?? 0] = _current;
                break;
        }
    }

    public void Append(string text) => _current?.Append(text);

    public PoEntry Build() => new(
        _context?.ToString(),
        _msgId.ToString(),
        _hasPlural ? _msgIdPlural.ToString() : null,
        [.. _msgStrs.Values.Select(text => text.ToString())],
        IsFuzzy,
        _line
    );
}
