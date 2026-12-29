using SlitsWebApi.Models;
using System;
using System.Threading.Tasks;

namespace SlitsWebApi.Helpers
{
    public static class AuditHelper
    {
        public static async Task LogAsync(SlitsDbContext db, string email, string action, string tableName, string oldVal, string newVal, string screen)
        {
            try
            {
                var audit = new AuditLog
                {
                    UserEmail = string.IsNullOrEmpty(email) ? "Anonymous/System" : email,
                    Action = action,
                    TableName = tableName,
                    OldValue = oldVal,
                    NewValue = newVal,
                    Screen = screen,
                    Timestamp = DateTime.UtcNow
                };
                db.AuditLogs.Add(audit);
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Audit logging failed: " + ex.Message);
            }
        }
    }
}
