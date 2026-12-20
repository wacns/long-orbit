namespace LongOrbit.Core
{
    /// <summary>
    /// Build queue text (v0.24.0): the job report lines when a queued stage starts, the Queue
    /// buttons of the Megaprojects and Terraforming cards and the Build queue card on the Command tab.
    /// </summary>
    public static partial class Strings
    {
        private static void AddBuildQueue(StringTable t)
        {
            t.Add("job.queue_mega_started", "{0}: queued stage {1} started")
             .Add("job.queue_terraform_started", "{0}: queued terraforming stage {1} started");

            // Megaprojects card (Command tab) and Terraforming card (colony sheet)
            t.Add("hud.mega.queue", "Queue next: stage {0}  -  {1}  -  {2}")
             .Add("hud.mega.queued", "Stage {0} queued: starts in {1}")
             .Add("hud.mega.all_queued", "Every stage left is under way or queued.")
             .Add("hud.terraform.queue", "Queue next: stage {0}  -  {1}  -  {2}")
             .Add("hud.terraform.queued", "Stage {0} queued: starts in {1}")
             .Add("hud.terraform.all_queued", "Every stage left is under way or queued.")
             .Add("hud.queue.full", "The queue is full: {0} stages already wait. Cancel one on the Command tab, or wait for the next to start.");

            // Build queue card (Command tab)
            t.Add("hud.queue.title", "Build queue")
             .Add("hud.queue.intro", "Stages waiting their turn. Each is paid when it is queued and starts by itself the moment the stage ahead of it finishes, even while you are away. Up to {0} megaproject stages and {0} terraforming stages can wait. Cancel gives back everything a stage cost.")
             .Add("hud.queue.empty", "Nothing is queued. While a stage is building, the Megaprojects card and a colony's Terraforming card offer Queue next.")
             .Add("hud.queue.lines", "Megaprojects: {0} of {1} queued  -  Terraforming: {2} of {3} queued")
             .Add("hud.queue.item_mega", "{0}. {1}, stage {2}")
             .Add("hud.queue.item_terraform", "{0}. Terraforming {1}, stage {2}")
             .Add("hud.queue.when", "Starts in {0}, ready in {1}")
             .Add("hud.queue.when_marked", "Waiting  -  starts in {0}, ready in {1}")
             .Add("hud.queue.paid", "Paid: {0}")
             .Add("hud.queue.cancel", "Cancel")
             .Add("hud.queue.refund", "Refunded: {0}")
             .Add("hud.queue.refund_sold", "Refunded: {0}. The station had no room for {1} alloy, so it was sold for {2} credits.");
        }
    }
}
