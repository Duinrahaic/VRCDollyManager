<div align="center">

   ![Logo](assets/DollyManagerLogo.png)
    <h1>Dolly Manager</h1>
    <p> A Dolly Manager for VRChat</p>
</div>


<div align="center">

[Key Features](#key-features) •
[Pre-requisites](#pre-requisites) •
[How To Use](#how-to-use) •
[Support](#support) •
[Other Projects](#other-projects) •
[AI Disclosure](#ai-disclosure) •
[License](#license)

</div>

<br>
<br>

<div align="center">

  ![Dolly Manager Example](assets/DM-Example.gif)

</div>
 


## Key Features

<ul style="font-size: 16px;">
  <li>🏷️ <strong>Labeling</strong> - Tag & rename your dollies so they are searchable and easily identifiable.</li>
  <li>📽️ <strong>3D Preview</strong> - View your dollies in 3D before you load them into VRChat.</li>
  <li>👍 <strong>Non-Invasive</strong> - Manage your dollies with ease without worrying about modifying the original files.</li>
  <li>🪶 <strong>Lightweight</strong> - Dolly Manager is a lightweight application that doesn't require any additional dependencies.</li>
  <li>📶 <strong>OSC Enabled</strong> - Uses OSC Query for easy integration and support. Load dollies with a single click.</li>
  <li>👀 <strong>Monitoring</strong> - Dolly Manager automatic watches and ingests new dollies as they are created.</li>
  <li>📦 <strong>Sharing</strong> - Share dolly content by copying the file directly to your clipboard. </li>
</ul>

## Pre-Requisites

- [VRChat](https://vrchat.com/home/download) - Dolly Manager is designed to work with VRChat.
- OSC Must be enabled in your VRChat settings. You can do this by going to the VRChat settings and enabling the "Enable OSC" option.
- Dolly Manager is compiled with the .net runtime to ensure immediate use. 

## Installation

Download `VRCDollyManager-win-Setup.exe` from the [latest release](https://github.com/Duinrahaic/VRCDollyManager/releases/latest) and run it. Later versions update from inside the app.

The installer isn't code-signed, so Windows may show "Windows protected your PC". Choose **More info → Run anyway**.

### Upgrading from 1.2.0 or older

These versions have no updater, so run the new installer once. Your dollies and settings are kept.

If **Auto-launch with SteamVR** is on, turn it off and on again in the new version. Then delete the folder you extracted the old version to.

## How To Use

### General Use

1. Open the Dolly Manager application.
2. Search and select the dolly you want to manage. It shows in 3D, with its name at the top right.
3. Click the name to rename the dolly.
4. Click the `Tags` button to add or remove tags from the dolly.
5. Click the `Load` button to load the selected dolly into VRChat.
   - If you want to load the dolly relative to your current position, click the `Relative` button.
   - Note: Loading a will only be available if OSC is enabled and connected. 

### Chaining
1. Select a dolly and click the `Queue` button to add it to the chain in the `Director` panel.
2. Type a name in the chain box to save it. Pick an existing name to load that chain. Changes save automatically.
3. Select a dolly in the chain and use the arrows to reorder it or `X` to remove it.
4. Click `Play` to play the chain back-to-back. Each dolly is loaded and played when the previous one finishes.
   - Skip back / forward jumps between dollies while the chain plays.
   - Loop repeats the whole chain or the current dolly. Shuffle randomizes the order.
   - The face button turns on Look-At-Me while the chain plays so the camera stays on your face.
5. Chains are stored in `Documents/VRChat/DollyManager/Chains`.

### Exporting
1. Select the dolly you want to export.
2. Click the `More` button at the top right.
3. Click `Copy`.
4. Share the copied file with your friends or paste it somewhere else.

### Importing
1. Drag and drop the dolly file into the Dolly Manager window.
2. The dolly will be automatically ingested and added to the list.
3. If the name is already taken, both dollies are kept and the imported one gets a number, such as `shot (2).json`.


### OSC Addresses
The following are OSC address that are supported for controlling the Dolly Manager from your avatar.

 Address       | Type    | Descripton                   |
 |---------------|---------|------------------------------|
| VDM_Delay_Inc | Boolean | Increases Delay              |
| VDM_Delay_Dec | Boolean | Decreases Delay              |
| VDM_Play      | Boolean | Plays Currently Loaded Dolly | 
| VDM_Stop      | Boolean | Stops Currently Loaded Dolly | 

Additionally, a pre-made version of the avatar menu can be purchased [here]()


## Contact & Support

For additional support, please consider joining my discord server [here](https://duinrahaic.booth.pm/items/6930308).

[![Ko-fi](https://img.shields.io/badge/Ko--fi-F16061?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/Duinrahaic)
[![X](https://img.shields.io/badge/X-000000?style=flat-square&logo=x&logoColor=white)](https://x.com/Duinrahaic)
[![Bluesky](https://img.shields.io/badge/Bluesky-00A0DC?style=flat-square&logo=bluesky&logoColor=white)](https://bsky.app/profile/duinrahaic.app)
[![GitHub](https://img.shields.io/badge/GitHub-181717?style=flat-square&logo=github&logoColor=white)](https://github.com/Duinrahaic)

## Other Projects
- [Fit OSC](https://github.com/Duinrahaic/FitOSC) -  An Avatar Treadmill Controller for VRChat
- [VRCPictureToClipboard](https://github.com/Duinrahaic/VRCPictureToClipboard) - A tool to copy the latest picture from VRChat to your clipboard.



## AI Disclosure

I created and maintained Dolly Manager before using AI tools. I now use them to help with code and documentation. The project's direction, code style, and quality standards are still my own.

## License

Dolly Manager is licensed under the MIT License. Modify and distribute as needed.
