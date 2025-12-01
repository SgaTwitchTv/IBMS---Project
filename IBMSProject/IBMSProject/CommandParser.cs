using System;
using System.Text;

namespace BackupManager;

public record ParseCommand(string name, List<string> Args);

public class CommandParser
{
	public ParseCommand Parse(string inp)
	{
		var parts = new List<string>();
		var sb = new StringBuilder();
		bool inquotes = false;

		for (int i = 0; i < inp.Length; i++)
		{
			if (inp[i] == '"')
			{
				inquotes = true;
				continue;
			}

			if (char.IsWhiteSpace(inp[i]) && !inquotes)
			{
				if (sb.Length > 0)
				{
					parts.Add(sb.ToString());
					sb.Clear();
				}
			}
			else
			{
				sb.Append(inp[i]);
			}
		}

		if (sb.Length > 0)
		{
			parts.Add(sb.ToString());
		}
		if(inquotes)
		{
			throw new ArgumentException("nie zamknol");
		}
		if(parts.Count == 0)
		{
			throw new ArgumentException("pusto");
		}

		string name = parts[0];
		var args = parts.Skip(1)
						.Select(s => s.StartsWith('"') && s.EndsWith('"') ? s[1..^1] : s)
						.ToList();

		return new ParseCommand(name, args);
	}
}
