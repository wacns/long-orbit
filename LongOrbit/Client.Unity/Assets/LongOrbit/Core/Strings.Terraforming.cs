namespace LongOrbit.Core
{
    /// <summary>
    /// Terraforming text (v0.21.0): the attributes a world's stages change, what each stage does on
    /// each kind of world, the job report lines and the Terraforming card of the colony sheet.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>"atmosphere", "water", "temperature", "biosphere".</summary>
        public static string TerraformAttributeKey(TerraformAttribute a) { return a.ToString().ToLowerInvariant(); }

        /// <summary>"Atmosphere", "Water", "Temperature", "Biosphere".</summary>
        public static string TerraformAttributeName(TerraformAttribute a) { return T("terraform.attr." + TerraformAttributeKey(a)); }

        /// <summary>What a stage that changes this attribute does on this kind of world, e.g. "Warm the frozen crust".</summary>
        public static string TerraformStepName(BodyType type, TerraformAttribute a)
        {
            return T("terraform.step." + type.ToString().ToLowerInvariant() + "." + TerraformAttributeKey(a));
        }

        private static void AddTerraforming(StringTable t)
        {
            t.Add("terraform.attr.atmosphere", "Atmosphere")
             .Add("terraform.attr.water", "Water")
             .Add("terraform.attr.temperature", "Temperature")
             .Add("terraform.attr.biosphere", "Biosphere");

            // One line per stage a kind of world goes through (TerraformCatalog).
            t.Add("terraform.step.rocky.atmosphere", "Thicken the atmosphere")
             .Add("terraform.step.rocky.water", "Fill the lowlands with water")
             .Add("terraform.step.rocky.biosphere", "Seed plant life")
             .Add("terraform.step.desert.water", "Bring water to the dry basins")
             .Add("terraform.step.desert.atmosphere", "Thicken the atmosphere")
             .Add("terraform.step.desert.biosphere", "Seed plant life")
             .Add("terraform.step.frozen.temperature", "Warm the frozen crust")
             .Add("terraform.step.frozen.water", "Melt the ice into seas")
             .Add("terraform.step.frozen.biosphere", "Seed plant life")
             .Add("terraform.step.volcanic.temperature", "Cool the lava fields")
             .Add("terraform.step.volcanic.atmosphere", "Clear the ash from the air")
             .Add("terraform.step.volcanic.biosphere", "Seed plant life")
             .Add("terraform.step.ocean.temperature", "Even out the climate")
             .Add("terraform.step.ocean.biosphere", "Spread life across the islands");

            t.Add("job.terraform_stage", "{0}: terraforming stage {1} of {2} complete")
             .Add("job.terraform_complete", "{0} is fully terraformed. A new building site is open.");

            // Terraforming card (colony sheet)
            t.Add("hud.terraform.title", "Terraforming")
             .Add("hud.terraform.intro", "A long project that makes this world more welcoming, one stage at a time. Each stage adds {0} to ore extraction, smelting and laboratory output here, and the last one opens a new building site. Nothing is ever undone.")
             .Add("hud.terraform.needs_research", "Terraforming needs the {0} research.")
             .Add("hud.terraform.needs_tier", "Grow this colony to a {0} to start terraforming.")
             .Add("hud.terraform.stages", "{0} of {1}")
             .Add("hud.terraform.complete", "Complete")
             .Add("hud.terraform.attr_value", "{0} of {1}")
             .Add("hud.terraform.attr_done", "{0} of {1} (done)")
             .Add("hud.terraform.bonus_now", "Now: +{0} ore extraction, smelting and laboratory output here.")
             .Add("hud.terraform.site_open", "The terraformed site is open: one more facility can be built here.")
             .Add("hud.terraform.next", "Stage {0}: {1}. Adds +{2} to production here.")
             .Add("hud.terraform.next_last", "Stage {0}: {1}. Adds +{2} to production here and opens a new building site.")
             .Add("hud.terraform.start", "Start stage {0}  -  {1}  -  {2}")
             .Add("hud.terraform.working", "Stage {0}: {1}. Ready in {2}")
             .Add("hud.terraform.busy", "{0} is being terraformed. One stage is worked on at a time: queue this one and it starts by itself.");

            // Empire card (Command tab) and the world label in the system view
            t.Add("hud.empire.terraforming", "Terraforming")
             .Add("hud.empire.terraform_active", "{0}, stage {1} of {2}")
             .Add("hud.empire.terraform_idle", "None under way  -  {0} complete")
             .Add("world.terraforming", "{0}  -  terraforming");
        }
    }
}
