using System.Text;

namespace api_server.MapIcons
{
	/// <summary>
	/// A small reader for the pack's manifest (RFC 4180): quoted fields, doubled quotes inside them, line breaks inside quotes, CRLF or LF
	/// line ends and an optional byte order mark. Names such as "ALERT, ACCIDENT" depend on the quoting being right.
	/// </summary>
	internal static class MapIconCsv
	{
		/// <summary>Splits <paramref name="text"/> into rows of fields. Blank lines are skipped. More than <paramref name="maxRows"/> rows is a <see cref="FormatException"/>.</summary>
		public static List<List<string>> Parse(string text, int maxRows)
		{
			var rows = new List<List<string>>();
			var row = new List<string>();
			var field = new StringBuilder();
			var inQuotes = false;
			var rowHasContent = false;

			void EndRow()
			{
				if (rowHasContent || field.Length > 0 || row.Count > 0)
				{
					row.Add(field.ToString());
					rows.Add(row);
					if (rows.Count > maxRows)
					{
						throw new FormatException($"The manifest has more than {maxRows} rows.");
					}
				}
				row = [];
				field.Clear();
				rowHasContent = false;
			}

			var i = text.Length > 0 && text[0] == '﻿' ? 1 : 0;
			for (; i < text.Length; i++)
			{
				var c = text[i];
				if (inQuotes)
				{
					if (c != '"')
					{
						field.Append(c);
					}
					else if (i + 1 < text.Length && text[i + 1] == '"')
					{
						field.Append('"');
						i++;
					}
					else
					{
						inQuotes = false;
					}
					continue;
				}

				switch (c)
				{
					// A quote opens a quoted field only at the start of a field; inside an unquoted field it is just a character.
					case '"' when field.Length == 0:
						inQuotes = true;
						rowHasContent = true;
						break;
					case ',':
						row.Add(field.ToString());
						field.Clear();
						rowHasContent = true;
						break;
					case '\r':
						break;
					case '\n':
						EndRow();
						break;
					default:
						field.Append(c);
						rowHasContent = true;
						break;
				}
			}

			if (inQuotes)
			{
				throw new FormatException("A quoted field in the manifest is not closed.");
			}
			EndRow();
			return rows;
		}
	}
}
