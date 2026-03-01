## Normal Map Generator Documentation

### Overview

The Normal Map Generator is a Unity Editor extension that allows you to easily generate normal maps, mask and the associated material from PNG files. This tool provides a convenient interface to select source folders, configure generation parameters, and view the resulting maps directly within the Unity Editor.

### Opening the Normal Map Generator Window

1. Open your Unity project.
2. Navigate to the top menu bar and click on `Window`.
3. Select `Normal Map Generator` from the dropdown menu.
4. The Normal Map Generator window will appear.

### Quick Start Guide

1. **Open the Normal Map Generator Window**:
    - Go to `Window` > `Normal Map Generator` in the Unity top menu bar.
2. **Select Source Folder**:

    - Click the `Select Source Folder` button.
    - Choose the folder containing your PNG files.

3. **Select PNG Files**:

    - In the displayed list, check the boxes next to the PNG files you want to process.

4. **Configure Generation Parameters**:

    - You can keep the paramters as they are or adjust the sliders and checkboxes under `Generation Parameters` as needed.
    - You must choose to save the normal map or the height map image to use with your sprite

5. **Process Files**:

    - Click the `Process Selected PNG Files` button.
    - Wait for the process to complete. The generated maps will be saved in the source folder, and thumbnails will be displayed in the window.

6. **Apply the normal map or height map**
    - In order to see the result and apply the normal map to the sprite, open the Sprite editor and add the normal map

### User Interface Overview

#### Source Folder Selection

-   **Select Source Folder**: This button allows you to select the source folder containing the PNG files. If a folder is selected, it displays the folder path. Click the button to open the folder selection dialog.
-   **Refresh PNG list**: Click this button to refresh the list of PNG files based on the current settings.

#### Options

-   **Get files recursively**: Toggle this option to include PNG files from subdirectories within the source folder.
-   **Exclude processed images**: Toggle this option to exclude images that already have processed suffixes like `_mask`, `_blur`, `_details`, `_height`, `_normal` from the list.

#### PNG Files Selection

The PNG files found in the source folder will be displayed in a scrollable area with multiple columns for easier selection. Each file can be selected or deselected using the checkboxes next to their names.

#### Generation Parameters

-   **Blur shape force**: Adjust the intensity of the blur applied to the shape.
-   **Number of blur shape passes**: Set the number of passes for the blur effect.
-   **Blur details force**: Adjust the intensity of the blur applied to the details.
-   **Details amount**: Control the amount of detail added to the image.
-   **Mask border width**: Set the width of the mask border.
-   **Save alpha images**: Toggle to save the alpha mask images.
-   **Save blurred shape images**: Toggle to save the blurred shape images.
-   **Save detail images**: Toggle to save the detail images.
-   **Save height map images**: Toggle to save the height map images.
-   **Save normal map images**: Toggle to save the normal map images.
-   **Save mask map images**: Toggle to save the mask map images.
-   **Create material from Sprite-Lit-Default**: Toggle to create a material using the Sprite-Lit-Default shader with the generated maps.

#### Process Button

-   **Process Selected PNG Files**: Click this button to start processing the selected PNG files based on the configured parameters. The resulting maps will be generated and saved in the source folder.

#### Processed Image Thumbnails

After processing, thumbnails of the generated maps (original, alpha, blur, details, height, normal, mask) will be displayed for quick preview.

### Applying Normal Maps and Masks in the Sprite Editor

Follow these steps to apply normal maps and masks to your sprites in Unity:

#### Steps

1. **Import Textures**:

    - Ensure generated normal maps (or height maps) and masks are in your Unity project folder.

2. **Select Sprite**:

    - In the Project window, select your sprite.

3. **Open Sprite Editor**:

    - In the Inspector window, click `Sprite Editor`.

4. **Set Up Normal Map**:

    - Ensure the normal map texture type is set to `Normal Map` in Texture Import Settings.
    - In the Sprite Editor, click `Secondary Textures` -> `+`.
    - Name it `Normal Map` and assign the saved normal map or height map texture.
    - Click `Apply`.

5. **Set Up Mask Map**:

    - Ensure the mask texture type is set to `Default`.
    - In the Sprite Editor, click `Secondary Textures` -> `+`.
    - Name it `Mask` and assign the mask texture.
    - Click `Apply`.
    - Now every time you use this sprite with a Sprite lit default shader,

6. **Assign Material**:

    - Alternatively, you can save / use the generated material with the `Universal Render Pipeline/2D/Sprite-Lit-Default` shader.

### Tips

-   Ensure proper lighting in your scene and enable the use of normal maps in the light object to see the effects.
-   Experiment with different blur and detail settings to achieve the desired effect.
-   Regularly save your project and back up important files before processing large batches of images.

By following this guide, you can efficiently generate normal maps and other related maps for your PNG files using the Normal Map Generator in Unity.
