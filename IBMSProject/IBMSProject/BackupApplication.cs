using System;
using System.IO;
using System.Threading.Tasks;

namespace BackupManager;

public class BackupApplication
{
	private readonly BackupManager _backupManager = new();
	private readonly CommandParser _parser = new();
	private bool _isRunning = true;

	private readonly string[] Commands =
	{
        "add <source> <target1> [<target2> ...]",
        "end <source> <target1> [<target2> ...]",
        "list",
        "restore <source> <target>",
        "exit"
    };

    private void PrintDziendobry()
    {
        Console.WriteLine("Interactive Backup Managment System => IBMS");
        Console.WriteLine("Avilable commands:");
        foreach (var cmd in Commands)
        {
            Console.WriteLine($" - {cmd}");
        }
        Console.WriteLine("Use quotes for paths with spaces like: \\\"C:\\\\My Folder\\\"\"");
        Console.WriteLine();
    }
    private void Usage(string command)
    {
        Console.WriteLine($"Invalid arguments for command: {command}");
        switch (command.ToLowerInvariant())
        {
            case "add":
                Console.WriteLine("Usage: add <source path> <target path1> [<target path2> ...]");
                Console.WriteLine("   Example: add \"C:\\My Docs\" D:\\Backup1 D:\\Backup2 \"E:\\My Backup\"");
                break;

            case "end":
                Console.WriteLine("Usage: end <source path> <target path1> [<target path2> ...]");
                Console.WriteLine("   Example: end \"C:\\My Docs\" D:\\Backup1");
                break;

            case "restore":
                Console.WriteLine("Usage: restore <source path> <backup target path>");
                Console.WriteLine("   Example: restore \"C:\\My Docs\" D:\\Backup1");
                break;
        }
    }

    public async Task RunAsync()
    {
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Console.WriteLine("\nctrl+c => ktos przerwal operacje");
            _isRunning = false;
        };

        PrintDziendobry();

        while(_isRunning)
        {
            Console.Write("IBMS> ");
            string? inp = Console.ReadLine();
            if(string.IsNullOrWhiteSpace(inp))
            {
                continue;
            }

            try
            {
                var cmd = _parser.Parse(inp);

                switch(cmd.name.ToLowerInvariant())
                {
                    case "add":
                        if(cmd.Args.Count < 2)
                        {
                            Usage("add");
                        }
                        else
                        {
                            await _backupManager.AddBackupAsync(cmd.Args[0], cmd.Args.Skip(1).ToList());
                        }
                        break;

                    case "end":
                        if(cmd.Args.Count < 2)
                        {
                            Usage("end");
                        }
                        else
                        {
                            _backupManager.EndBackup(cmd.Args[0], cmd.Args.Skip(1).ToList());
                        }
                        break;

                    case "list":
                        _backupManager.ListBackups();
                        break;

                    case "restore":
                        if(cmd.Args.Count != 2)
                        {
                            Usage("restore");
                        }
                        else
                        {
                            await _backupManager.RestoreBackupAsync(cmd.Args[0], cmd.Args[1]);
                        }
                        break;

                    case "exit":
                        Console.WriteLine("Shutting down IBMS...");
                        _backupManager.ShutdownAll();
                        _isRunning = false;
                        break;

                    default:
                        Console.WriteLine($"Unknown command: {cmd.name}");
                        foreach(var c in Commands)
                        {
                            Console.WriteLine($" - {c}");
                        }
                        break;
                }
            }
            catch(Exception ex)
            {
                Console.WriteLine($"no cos strzelilo {ex.Message}");
            }
        }

        _backupManager.ShutdownAll();
        _isRunning = false;
    }
}
