using System.Text;
using System.Text.Json;

namespace ModForgeStudio;

public static class Exporter
{
    // Each export is independent. Never execute or overwrite a Gradle build supplied by a project file.
    public static string Write(ModProject p, string parent)
    {
        p.Validate();
        p.ValidateSymbols(true);
        foreach (var behavior in p.Behaviors) behavior.Check(building: true);
        bool events = p.Behaviors.Any(b => b.Enabled);
        if (!events && p.Items.Count == 0) throw new InvalidDataException("请启用至少一个行为或添加物品。");
        bool fabric = p.Loader == Loader.Fabric;
        string folder = Path.Combine(parent, $"{p.Id}-{p.Loader}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
        Directory.CreateDirectory(folder);
        void Put(string relative, string text)
        {
            var path = Path.Combine(folder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }
        const string resources = "src/main/resources/";
        void Json(string path, object data) => Put(resources + path, JsonSerializer.Serialize(data, ModProject.Json));
        string asset = $"assets/{p.Id}/";
        var names = new Dictionary<string, string>();
        var registrations = new StringBuilder();
        foreach (var item in p.Items)
        {
            names[$"item.{p.Id}.{item.Id}"] = item.Name;
            Json($"{asset}models/item/{item.Id}.json", new
            {
                parent = "minecraft:item/" + (item.Sword ? "handheld" : "generated"),
                textures = new { layer0 = $"{p.Id}:item/{item.Id}" }
            });
            var dir = Path.Combine(folder, resources, asset, "textures/item");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, item.Id + ".png"), Textures.Encode(item.Image));
            string expr = item.Sword
                ? $"new Blade({item.Damage}, {item.Durability}, {item.Burn})"
                : $"new Item(new Item.Properties().stacksTo({item.Stack}))";
            registrations.AppendLine(fabric
                ? $"        Registry.register(BuiltInRegistries.ITEM, ResourceLocation.fromNamespaceAndPath(MOD_ID, \"{item.Id}\"), {expr});"
                : $"        items.register(\"{item.Id}\", () -> {expr});");
        }
        foreach (var locale in new[] { "zh_cn", "en_us" }) Json($"{asset}lang/{locale}.json", names);
        Put("settings.gradle", """
            pluginManagement {
                repositories {
                    maven { url = 'https://maven.fabricmc.net/' }
                    maven { url = 'https://maven.neoforged.net/releases/' }
                    gradlePluginPortal()
                    mavenCentral()
                }
            }
            """ + $"\nrootProject.name = '{p.Id}'\n");
        string plugin = fabric ? "id 'fabric-loom' version '1.9.2'" : "id 'net.neoforged.moddev' version '2.0.80'";
        string target = fabric ? """
            dependencies {
                minecraft 'com.mojang:minecraft:1.21.1'
                mappings loom.officialMojangMappings()
                modImplementation 'net.fabricmc:fabric-loader:0.16.14'
            }
            """ : $$"""
            neoForge {
                version = '21.1.172'
                runs {
                    client { client() }
                    server { server() }
                }
                mods {
                    "{{p.Id}}" { sourceSet sourceSets.main }
                }
            }
            """;
        if (events && fabric) target += "\nloom { mixin { defaultRefmapName = '" + p.Id + ".refmap.json' } }\n";
        Put("build.gradle", $$"""
            plugins {
                {{plugin}}
            }
            group = 'studio.modforge'
            version = '1.0.0'
            base { archivesName = '{{p.Id}}-{{p.Loader}}-1.21.1' }
            java { toolchain { languageVersion = JavaLanguageVersion.of(21) } }
            tasks.withType(JavaCompile).configureEach { options.encoding = 'UTF-8' }
            {{target}}
            """);
        string header;
        string tail;
        if (fabric)
        {
            Json("fabric.mod.json", new
            {
                schemaVersion = 1,
                id = p.Id,
                version = "1.0.0",
                name = p.Name,
                mixins = events ? new[] { p.Id + ".mixins.json" } : Array.Empty<string>(),
                entrypoints = new { main = new[] { $"studio.modforge.m_{p.Id}.Main" } },
                depends = new { fabricloader = ">=0.16.14", minecraft = "1.21.1", java = ">=21" }
            });
            header = """
                import net.fabricmc.api.ModInitializer;
                import net.minecraft.core.Registry;
                import net.minecraft.core.registries.BuiltInRegistries;
                import net.minecraft.resources.ResourceLocation;

                public final class Main implements ModInitializer {
                    @Override public void onInitialize() {
                """;
            tail = "";
        }
        else
        {
            Put(resources + "META-INF/neoforge.mods.toml", $$"""
                modLoader="javafml"
                loaderVersion="[4,)"
                license="All Rights Reserved"
                [[mods]]
                modId="{{p.Id}}"
                version="1.0.0"
                displayName="{{p.Name.Replace("\\", "\\\\").Replace("\"", "\\\"")}}"
                [[dependencies.{{p.Id}}]]
                modId="minecraft"
                type="required"
                versionRange="[1.21.1]"
                ordering="NONE"
                side="BOTH"
                [[dependencies.{{p.Id}}]]
                modId="neoforge"
                type="required"
                versionRange="[21.1.172,21.2)"
                ordering="NONE"
                side="BOTH"
                """ + (events ? $"\n[[mixins]]\nconfig=\"{p.Id}.mixins.json\"\n" : ""));
            header = """
                import net.neoforged.bus.api.IEventBus;
                import net.neoforged.fml.common.Mod;
                import net.neoforged.neoforge.registries.DeferredRegister;

                @Mod(Main.MOD_ID)
                public final class Main {
                    public Main(IEventBus bus) {
                        DeferredRegister.Items items = DeferredRegister.createItems(MOD_ID);
                """;
            tail = "        items.register(bus);\n";
        }
        Put($"src/main/java/studio/modforge/m_{p.Id}/Main.java", $$"""
            package studio.modforge.m_{{p.Id}};

            import net.minecraft.world.item.*;
            import net.minecraft.world.entity.LivingEntity;
            import net.minecraft.world.item.crafting.Ingredient;
            import net.minecraft.tags.TagKey;
            import net.minecraft.world.level.block.Block;
            {{header}}
            {{registrations}}{{tail}}    }

                public static final String MOD_ID = "{{p.Id}}";

                // TieredItem reads durability from its tier during construction.
                private record BladeTier(int uses) implements Tier {
                    @Override public int getUses() { return uses; }
                    @Override public float getSpeed() { return Tiers.WOOD.getSpeed(); }
                    @Override public float getAttackDamageBonus() { return 0.0F; }
                    @Override public int getEnchantmentValue() { return Tiers.WOOD.getEnchantmentValue(); }
                    @Override public Ingredient getRepairIngredient() { return Tiers.WOOD.getRepairIngredient(); }
                    @Override public TagKey<Block> getIncorrectBlocksForDrops() { return Tiers.WOOD.getIncorrectBlocksForDrops(); }
                }

                private static final class Blade extends SwordItem {
                    private final int burn;

                    Blade(int damage, int durability, int burn) {
                        this(new BladeTier(durability), damage, burn);
                    }

                    private Blade(Tier tier, int damage, int burn) {
                        super(tier, new Item.Properties()
                            .attributes(SwordItem.createAttributes(tier, damage - 1, -2.4F)));
                        this.burn = burn;
                    }

                    @Override public boolean hurtEnemy(ItemStack stack, LivingEntity target, LivingEntity attacker) {
                        if (burn > 0 && !target.level().isClientSide()) target.igniteForSeconds(burn);
                        return super.hurtEnemy(stack, target, attacker);
                    }
                }
            }
            """);
        BehaviorCompiler.Write(p, Put);
        Put("README.txt", $"Minecraft 1.21.1 / {p.Loader} / JDK 21 / Gradle 8.12.1\ngradle runClient\ngradle build\n\n" +
            string.Join("\n", p.Behaviors.Where(b => b.Enabled).Select(b => $"{b.Entry.Title} → {b.Name}")) + "\n" +
            string.Join("\n", p.Items.Select(i => $"/give @s {p.Id}:{i.Id}")));
        return folder;
    }
}
