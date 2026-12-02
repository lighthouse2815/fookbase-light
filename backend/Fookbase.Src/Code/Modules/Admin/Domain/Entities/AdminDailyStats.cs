using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Admin.Entities;

internal sealed class AdminDailyStats
{
    [Key]
    public DateOnly Day { get; private set; }
    public int NewUsers { get; private set; }
    public int VisiblePosts { get; private set; }
    public int NewReports { get; private set; }
}
