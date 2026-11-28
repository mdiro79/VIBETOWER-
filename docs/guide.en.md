# VibeTower user guide

[Home](../README.md) · [راهنمای فارسی](guide.fa.md) · [Windows installer](https://github.com/mdiro79/VIBETOWER-/releases)

The guide includes Windows previews and illustrations from the original VibeTower design. Some labels and control positions differ in the design illustrations.

## Launcher and themes

Click the floating star to open the radial menu. Drag the launcher to move it. Press Esc or click away to dismiss the menu. The star at the center of the open menu is a placeholder. Choose **Light** or **Dark** in Settings. Turn on **Reduce motion** to use instant feedback. VibeTower also respects Windows animation settings.

![The app’s radial menu, with Settings below it](images/menu.png)

![The app’s radial menu in the dark theme](images/menu-dark.png)

![Light radial menu and floating icon design](../ui%20pics/Dreamy%20Glass%20Radial%20Menu%20UI.png)

![Dark radial menu and recording controls design](../ui%20pics/Glowing%20Radial%20Menu%20UI%20Collage.png)

## Screenshot

1. Open **Screenshot**, then drag around the area you want. The glowing outline marks the selected area. Release the mouse to capture it.
2. The image stays over that region while you switch windows. Choose **PNG**, **JPEG**, or **WebP** and one of five quality levels in the accompanying bar. PNG at level 5 keeps the original dimensions.
3. When the bar shows the file is ready, drag the image into File Explorer or another app that accepts files. **Save** exports a copy to a folder you select, with a unique filename. **Shelf** puts it below the launcher.

Move the launcher onto the desired monitor before starting a capture. Each selection is confined to that monitor.

![Glowing capture selection, screenshot preview and format controls design](../ui%20pics/Neon%20Glass%20Screenshot%20Recorder%20UI.png)

## Record

1. Set the capture quality, microphone, system audio, and pointer options in **Settings**. Audio capture is off initially.
2. Open **Record** and drag on the monitor. Releasing the mouse starts recording. The glowing outline stays around the area. Press **Pause**, **Resume**, or **Stop** from the recording bar.
3. Choose **MP4**, **WebM**, or **MKV** and the export quality in the recording bar or the preview. The selected capture quality determines the source detail and frame rate. Exporting at a higher setting cannot add detail.
4. After **Stop**, click **Play** to check the video. Drag the preview to copy the file, choose **Shelf** to keep it handy, or **Save** to create a copy in another folder. VibeTower can recover completed recording fragments on launch after an unexpected interruption.

![Screen selection, export controls, dragging a file to a chat, and capture stack design](../ui%20pics/Purple%20UI%20Capture%20Workflow.png)

## Capture Shelf

Drag a screenshot or completed recording to **Drop here** below the launcher, or press **Shelf** in the preview. Hover over a card to lift it, click it to open an image or video preview, and scroll to see older stacked cards. Drag a card or its preview into an app that supports file drops. Click **Captures** below the cards to open the capture library, where you can also find captures that are off the shelf, remove cards, or delete a capture.

## Work Pulse

1. Open **Work Pulse** and enter a job name and a duration. Use minutes or a time such as `00:05:30`.
2. Press **Start** for that job. You can run timers independently and pause, resume, or reset each one. Use **…** to edit or delete a job.
3. At zero, VibeTower plays the Windows alert sound and opens an alarm. **I did it** starts the same job again. A timer that expired while the app was closed is shown on the next launch.

![Work Pulse design with a list of jobs, active timer, and an alarm](../ui%20pics/Work%20Pulse%20Productivity%20Dashboard.png)

## Manage Skill

Drop a `SKILL.md` file, a skill folder, or a ZIP into **Manage Skill**. A folder is stored as a ZIP with its contents. The editor lets you rename the displayed entry, assign a category, choose a color and icon, or delete the entry. Use the search box or category filter to find a skill. Drag its card or the **Drag skill out** handle to copy the stored file.

## Manage Prompt

Open **Prompt**, use **Add prompt**, and write the text. Attach reference pictures using **+ Reference** or drop them on the editor. You can rename, categorize, color, and search prompts. Drag the prompt card or its **Drag prompt out** handle to export a UTF-8 text file and its reference files together. Choose a destination that accepts multiple attachments.

Skill and prompt windows open separately and are placed side by side if there is space. Press the header **+** to open another window on the same library, with an independent filter. Drag the title to move the window and use its lower-right grip to resize it. Choose a background swatch for each window. **×** closes the window and saves any pending edits.

![Skill and prompt design with search, references, separate windows and color swatches](../ui%20pics/Pastel%20Skill%20%26%20Prompt%20Workflow%20UI.png)

## Ideas

Choose **Ideas**, then **Add idea**, or use the header **+** to start a new idea in another window. Type or drop text, and drag photos or other files into the editor. Use categories, search, names, and colors to organize your ideas. **×** closes the window. Use **Delete** on the idea to remove it.

![Ideas design showing the editor, drag-and-drop attachments, categories and multiple pages](../ui%20pics/Dreamy%20Ideas%20Manager%20UI%20Tutorial.png)

## Settings and autosave

![VibeTower Settings on Windows, with library location, recording options, per-section limits and cache controls](images/settings.png)

Open **Settings** under the radial menu, from the launcher's right-click menu, or from the tray icon.

| Control | What to use it for |
| --- | --- |
| Theme and motion | Select Light or Dark and optionally reduce animation. |
| Library location | Choose an empty folder on a local drive. VibeTower copies the library, then switches to that folder. The old copy remains as a backup. |
| New recordings | Set capture quality, mouse pointer, system audio, and microphone. |
| Storage and memory | Read the app's RAM and each section's disk use. Set limits in MiB. Zero leaves a section unlimited. |
| Clear export cache | Remove temporary converted files. Saved originals, attachments, and copies in your chosen export folders stay available. |

Metadata changes and timer state are saved as you edit. Keep the library disk connected and writable. Capture originals are also saved internally. The **Save** button in a capture preview creates an additional copy wherever you choose.

Default library location is `%LOCALAPPDATA%\VibeTower\Library`. Backup before deleting a library folder. Uninstalling the program preserves the library.
