using System;
using BackupManager;

namespace BackupManagerApp
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            var app = new BackupApplication();
            await app.RunAsync();
        }
    }
}