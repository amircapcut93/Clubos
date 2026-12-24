using ClubOS.Infrastructure.Persistence;

namespace ClubOS.Tests;

public sealed class BackupRetentionTests
{
    [Fact]
    public void EncryptedMirror_IsPruned_ByRetentionCount()
    {
        var dir = Directory.CreateTempSubdirectory("clubos_mirror_").FullName;
        try
        {
            for (var i = 0; i < 5; i++)
            {
                var file = Path.Combine(dir, $"ClubOS_Dev_2026122{i}_220000.bak.enc");
                File.WriteAllText(file, "x");
                File.WriteAllText(file + ".sha256", "x");
            }

            Assert.Equal(0, SqlBackupService.PruneOldBackups(dir, "ClubOS_Dev", 2));
            Assert.Equal(3, SqlBackupService.PruneOldBackups(dir, "ClubOS_Dev", 2, ".bak.enc"));
            Assert.Equal(2, Directory.GetFiles(dir, "*.bak.enc").Length);
            Assert.Equal(2, Directory.GetFiles(dir, "*.sha256").Length);
        }
        finally { Directory.Delete(dir, true); }
    }
}
