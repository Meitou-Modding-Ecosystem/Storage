using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Production;
using Storage.Hauling;

namespace Storage.Tests;

/// <summary>
/// The storehouse hauler job (docs/storage.md "Haulers"): Shift and a right-click on the storehouse give it.
/// </summary>
public sealed class HaulerJobTests
{
    [Fact]
    public void Only_Hauling_to_jobs_on_a_storehouse_are_turned_into_the_hauler_job_last_first()
    {
        PermaJob[] jobs =
        [
            new(TaskType.OperateStorage, "house"),
            new(TaskType.OperateStorage, "crate"),
            new(TaskType.OperateMachinery, "house"),
            new(HaulerJobs.Type, "house"),
            new(TaskType.OperateStorage, "house2"),
        ];

        var found = HaulerJobs.HaulingToStorehouses(jobs, site => site.StartsWith("house", StringComparison.Ordinal)).ToList();

        Assert.Equal([(4, "house2"), (0, "house")], found);
    }
}
