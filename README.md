# Pet Appearance Overrides

Choose a pet appearance for each character in Warhammer 40,000 Rogue Trader. This standalone Unity Mod Manager mod supports the Cyber-Mastiff, Cyber-Eagle, Psyber-Raven and Servo-Skull Swarm. It uses the game's own models and leaves conviction ranks, abilities and idle behaviour unchanged.

**[Download version 1.0.1](https://github.com/cnieuweboer/RT-Pet-Appearance-Override/raw/refs/heads/main/dist/PetAppearanceOverrides-1.0.1.zip)** · Built against Rogue Trader 1.7.1.2340

## What's new in 1.0.1

Fixes an issue where pets with appearance overrides could stay invisible when combat started after a scene transition. The mod keeps the selected models loaded across transitions. Both the Dogmatic Psyber-Raven and Cyber-Eagle were verified in the parade encounter. Scripted hiding and idle departures remain unchanged.

To update, close the game and install the new ZIP over the previous version. Keep `Settings.xml` to preserve your selections.

## Installation and use

1. Close the game and install the linked mod ZIP through ModFinder RT. For manual installation, see [Readme.txt](Readme.txt).
2. Load a save and expand **Pet Appearance Overrides** in Unity Mod Manager.
3. Choose **Party** or **All companions**, select the owner and pick a look. Return to exploration outside combat to refresh an existing pet.

**Automatic** is the initial setting for everyone. It clears any override and lets the game handle future conviction changes. **Default** forces the original model. **Dogmatic**, **Iconoclast** and **Heretical** force the corresponding conviction appearance. Choices are saved per owner and campaign.

## Building from source

Build with PowerShell and a .NET SDK on Windows using the installed game and Unity Mod Manager assemblies.

    ./build.ps1 -GameDir 'C:\path\to\Warhammer 40,000 Rogue Trader' -Test

Use -ModManagerDir to override the default UnityModManager directory. The installable ZIP is created in build. No game assemblies are distributed.

The selector is based on Animation Overrides 2.2.2. The two Harmony hooks affect only the standard view factory and the pet conviction prefab lookup. The live refresh follows the game's ChangeAppearance sequence during exploration. Model IDs come from the Master_Keystone variants, following Faith, Hope and Corruption through the respective pet features to PetPolymorphRTBuff.

## In-game checks

1. Start with no settings. Check Automatic on the Rogue Trader and companions before and after the normal conviction unlock.
2. Select two owners with the same species and give them different looks. Check both models and verify pet abilities are unchanged.
3. Switch an aligned Rogue Trader to Default and back to Automatic. Check that the earned look returns. Repeat for a companion without an alignment.
4. Check each species, colour presets, character previews, area travel, save reload, combat exit and a second campaign.
