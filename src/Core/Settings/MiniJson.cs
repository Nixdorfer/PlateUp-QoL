using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// Small JSON reader / writer (Unity's JsonUtility has no dictionaries; Newtonsoft is not shipped with
/// the game). Objects = Dictionary&lt;string, object&gt; (insertion order kept by writing sorted where it
/// matters), arrays = List&lt;object&gt;, numbers = long when integral else double, plus string / bool / null.
/// </summary>
public static class MiniJson
{
	public static object Parse(string text)
	{
		Reader r = new Reader(text ?? "");
		r.SkipWs();
		object v = r.Value();
		r.SkipWs();
		if (!r.End)
		{
			throw new FormatException("trailing characters at " + r.Pos);
		}
		return v;
	}

	public static bool TryParseObject(string text, out Dictionary<string, object> obj)
	{
		obj = null;
		try
		{
			obj = Parse(text) as Dictionary<string, object>;
			return obj != null;
		}
		catch (FormatException)
		{
			return false;
		}
	}

	public static string Serialize(object value, bool pretty = false)
	{
		StringBuilder sb = new StringBuilder();
		Write(sb, value, pretty, 0);
		return sb.ToString();
	}

	private static void Write(StringBuilder sb, object v, bool pretty, int depth)
	{
		switch (v)
		{
		case null:
			sb.Append("null");
			break;
		case bool b:
			sb.Append(b ? "true" : "false");
			break;
		case string s:
			WriteString(sb, s);
			break;
		case long or int or short or byte:
			sb.Append(Convert.ToInt64(v, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
			break;
		case double or float or decimal:
		{
			double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
			if (double.IsNaN(d) || double.IsInfinity(d))
			{
				sb.Append("null");
			}
			else
			{
				string t = d.ToString("R", CultureInfo.InvariantCulture);
				// Keep the type on a round trip: 2.0 stays a double.
				if (t.IndexOf('.') < 0 && t.IndexOf('E') < 0 && t.IndexOf('e') < 0)
				{
					t += ".0";
				}
				sb.Append(t);
			}
			break;
		}
		case IDictionary dict:
		{
			sb.Append('{');
			bool first = true;
			foreach (DictionaryEntry e in dict)
			{
				if (!first)
				{
					sb.Append(',');
				}
				first = false;
				NewLine(sb, pretty, depth + 1);
				WriteString(sb, Convert.ToString(e.Key, CultureInfo.InvariantCulture));
				sb.Append(pretty ? ": " : ":");
				Write(sb, e.Value, pretty, depth + 1);
			}
			if (!first)
			{
				NewLine(sb, pretty, depth);
			}
			sb.Append('}');
			break;
		}
		case IEnumerable list:
		{
			sb.Append('[');
			bool first = true;
			foreach (object item in list)
			{
				if (!first)
				{
					sb.Append(',');
				}
				first = false;
				NewLine(sb, pretty, depth + 1);
				Write(sb, item, pretty, depth + 1);
			}
			if (!first)
			{
				NewLine(sb, pretty, depth);
			}
			sb.Append(']');
			break;
		}
		default:
			WriteString(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
			break;
		}
	}

	private static void NewLine(StringBuilder sb, bool pretty, int depth)
	{
		if (pretty)
		{
			sb.Append("\r\n").Append(' ', depth * 2);
		}
	}

	private static void WriteString(StringBuilder sb, string s)
	{
		sb.Append('"');
		foreach (char c in s)
		{
			switch (c)
			{
			case '"':
				sb.Append("\\\"");
				break;
			case '\\':
				sb.Append("\\\\");
				break;
			case '\n':
				sb.Append("\\n");
				break;
			case '\r':
				sb.Append("\\r");
				break;
			case '\t':
				sb.Append("\\t");
				break;
			default:
				if (c < 0x20)
				{
					sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
				}
				else
				{
					sb.Append(c);
				}
				break;
			}
		}
		sb.Append('"');
	}

	private sealed class Reader
	{
		private readonly string _s;

		public int Pos;

		public Reader(string s)
		{
			_s = s;
		}

		public bool End => Pos >= _s.Length;

		public void SkipWs()
		{
			while (Pos < _s.Length && char.IsWhiteSpace(_s[Pos]))
			{
				Pos++;
			}
		}

		private char Peek => Pos < _s.Length ? _s[Pos] : '\0';

		private FormatException Fail(string what) => new FormatException(what + " at " + Pos);

		public object Value()
		{
			SkipWs();
			char c = Peek;
			switch (c)
			{
			case '{':
				return Obj();
			case '[':
				return Arr();
			case '"':
				return Str();
			case 't':
				Word("true");
				return true;
			case 'f':
				Word("false");
				return false;
			case 'n':
				Word("null");
				return null;
			}
			if (c == '-' || (c >= '0' && c <= '9'))
			{
				return Num();
			}
			throw Fail("unexpected '" + c + "'");
		}

		private void Word(string w)
		{
			if (string.CompareOrdinal(_s, Pos, w, 0, w.Length) != 0)
			{
				throw Fail("expected " + w);
			}
			Pos += w.Length;
		}

		private Dictionary<string, object> Obj()
		{
			Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
			Pos++;
			SkipWs();
			if (Peek == '}')
			{
				Pos++;
				return d;
			}
			while (true)
			{
				SkipWs();
				if (Peek != '"')
				{
					throw Fail("expected key");
				}
				string k = Str();
				SkipWs();
				if (Peek != ':')
				{
					throw Fail("expected ':'");
				}
				Pos++;
				d[k] = Value();
				SkipWs();
				if (Peek == ',')
				{
					Pos++;
					continue;
				}
				if (Peek == '}')
				{
					Pos++;
					return d;
				}
				throw Fail("expected ',' or '}'");
			}
		}

		private List<object> Arr()
		{
			List<object> l = new List<object>();
			Pos++;
			SkipWs();
			if (Peek == ']')
			{
				Pos++;
				return l;
			}
			while (true)
			{
				l.Add(Value());
				SkipWs();
				if (Peek == ',')
				{
					Pos++;
					continue;
				}
				if (Peek == ']')
				{
					Pos++;
					return l;
				}
				throw Fail("expected ',' or ']'");
			}
		}

		private string Str()
		{
			StringBuilder sb = new StringBuilder();
			Pos++;
			while (true)
			{
				if (End)
				{
					throw Fail("unterminated string");
				}
				char c = _s[Pos++];
				if (c == '"')
				{
					return sb.ToString();
				}
				if (c != '\\')
				{
					sb.Append(c);
					continue;
				}
				if (End)
				{
					throw Fail("bad escape");
				}
				char e = _s[Pos++];
				switch (e)
				{
				case '"':
				case '\\':
				case '/':
					sb.Append(e);
					break;
				case 'b':
					sb.Append('\b');
					break;
				case 'f':
					sb.Append('\f');
					break;
				case 'n':
					sb.Append('\n');
					break;
				case 'r':
					sb.Append('\r');
					break;
				case 't':
					sb.Append('\t');
					break;
				case 'u':
					if (Pos + 4 > _s.Length || !int.TryParse(_s.Substring(Pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
					{
						throw Fail("bad \\u escape");
					}
					sb.Append((char)code);
					Pos += 4;
					break;
				default:
					throw Fail("bad escape");
				}
			}
		}

		private object Num()
		{
			int start = Pos;
			if (Peek == '-')
			{
				Pos++;
			}
			bool real = false;
			while (!End)
			{
				char c = Peek;
				if (c >= '0' && c <= '9')
				{
					Pos++;
				}
				else if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-')
				{
					real = true;
					Pos++;
				}
				else
				{
					break;
				}
			}
			string t = _s.Substring(start, Pos - start);
			if (!real && long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
			{
				return l;
			}
			if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
			{
				return d;
			}
			throw Fail("bad number");
		}
	}
}
