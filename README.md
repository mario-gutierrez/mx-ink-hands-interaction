# Hands + Stylus Demo

A Unity XR drawing demo that combines Logitech MX Ink stylus input with Meta hand tracking. Users can draw 3D strokes, inspect nearby strokes, and move one or more strokes using either the stylus front button or a pinch gesture from the hand that is not holding the stylus.

## Project Requirements

- Unity `6000.3.14f1`
- XR-capable target configured for OpenXR
- Logitech MX Ink stylus for stylus drawing and stylus grabbing
- Meta hand tracking runtime and tracked hand prefabs for hand grabbing
- Packages used by the core interaction:
  - Meta XR SDK Core `205.0.0`
  - Meta XR Interaction SDK OVR `205.0.0`
  - Unity Input System `1.19.0`
  - Unity OpenXR `1.18.0`

## Main Functionality

### Drawing

`LineDrawing` creates a new `LineRenderer` when drawing begins. Points are added from the MX Ink inking pose while the stylus tip or middle control supplies drawing input. The middle control also affects line width unless fixed width is enabled.

Each stroke is stored as a world-space GameObject named `line`. Width values are retained per point through the line renderer's animation curve.

### Stroke selection and highlighting

The current proximity threshold is `highlightThreshold`, serialized on `LineDrawing` and defaulted to `0.01` Unity units. With the usual Unity scale, this is approximately 1 cm.

Selection checks every line segment. A stroke is considered nearby when any segment is closer than the threshold to the active stylus or hand pose. All nearby strokes are highlighted together; selection is no longer limited to only the closest stroke.

The closest source determines which pose owns passive highlighting:

- MX Ink inking pose
- Free tracked hand pinch pose

An active stylus front-button press or hand pinch takes priority over passive proximity when both input sources are near strokes.

### Stylus grabbing

1. Move the MX Ink close to one or more strokes.
2. Press and hold the stylus front button.
3. The highlighted strokes follow the stylus position and rotation.
4. Release the front button to finish the grab.

The stylus handler provides haptic feedback when a stroke group is highlighted, grabbed, or released.

### Hand grabbing

The free hand is the hand opposite the side on which the MX Ink is detected. When that hand is tracked and its index finger is pinching:

1. Move the thumb/index pinch point close to one or more strokes.
2. Pinch to select and grab every stroke within the threshold.
3. Move or rotate the hand; the selected strokes follow the hand pose.
4. Release the pinch to finish the grab.

The pinch position is the midpoint between the thumb tip and index tip. The wrist rotation supplies the hand orientation. The implementation supports both Meta OVR hand bones and OpenXR hand bones when those skeleton types are present.

### Other controls

- MX Ink back control: undo the highlighted stroke group, or the last stroke when nothing is highlighted.
- Hold the back control: clear all strokes after the configured long-press duration.
- Drawing input cancels an active highlight/grab so drawing and manipulation do not conflict.

## Components

### `Assets/Logitech/Scripts/LineDrawing.cs`

Central drawing and stroke manipulation controller. It:

- Creates and stores line renderers.
- Adds world-space points and width curves.
- Finds all strokes within `highlightThreshold`.
- Applies highlight colors while preserving each stroke's original color.
- Captures original point arrays at grab start.
- Applies a shared position/rotation transform to all selected strokes.
- Handles undo, long-press clearing, stylus grabbing, and hand pinch grabbing.
- Locates left and right `OVRHand`/`OVRSkeleton` components automatically when references are not assigned.

The four hand fields are also serialized, so they can be assigned explicitly in the Inspector when a scene has multiple hand rigs.

### `Assets/Logitech/Scripts/StylusHandler.cs`

Defines the device-independent `StylusInputs` data contract and the base `StylusHandler` API. It exposes the current stylus pose, controls, tracking state, active state, and detected hand side to other systems.

### `Assets/Logitech/Scripts/VrStylusHandler.cs`

XR-specific MX Ink implementation. It:

- Enables the configured Input System actions.
- Detects Logitech device connection and disconnection.
- Determines whether the stylus is held in the left or right hand.
- Reads the stylus pose from the XR input device.
- Reads tip, middle, front, and back controls.
- Shows or hides the MX Ink and Touch controller models.
- Sends stylus haptic pulses and clicks.

### Meta hand tracking components

`OVRHand` supplies tracking validity and index pinch state. `OVRSkeleton` supplies the tracked thumb tip, index tip, and wrist transforms used to build the free-hand grab pose. These components are expected to be part of the active hand-tracking rig in the scene.

### `Assets/Logitech/OpenXR_InteractionProfile/LogitechMxInkProfile.cs`

Registers the Logitech MX Ink OpenXR interaction profile and its input controls with Unity's OpenXR input system.

### `Assets/InputSystem_Actions.inputactions`

Unity Input System action asset used by the project. The relevant action references are assigned to `VrStylusHandler` through the Inspector.

## Scene Setup

1. Open `Assets/Scenes/SampleScene.unity` in Unity.
2. Confirm the scene contains an active XR rig with Meta hand-tracking components for both hands.
3. Add or select the GameObject containing `LineDrawing`.
4. Assign its material, stylus handler, colors, and line-width settings.
5. Assign the four hand references if automatic discovery is unsuitable:
   - Left `OVRHand`
   - Left `OVRSkeleton`
   - Right `OVRHand`
   - Right `OVRSkeleton`
6. Confirm `VrStylusHandler` has its MX Ink model, controller models, and four Input System action references assigned.
7. Adjust `highlightThreshold` for the desired grab radius. For example, `0.02` is approximately 2 cm at a one-unit-per-meter scale.
8. Run on the target XR device and verify that the hand opposite the stylus is tracked before testing hand grabbing.

## Implementation Notes

- Strokes use world-space line renderer positions, so grabbing stores and transforms point arrays rather than moving a parent transform.
- Multiple selected strokes share the same captured grab pose and therefore preserve their relative layout while moving.
- Hand haptics are not generated by this implementation; haptic feedback is currently provided only through the MX Ink handler.
- The generated Unity project files and `Library`, `Temp`, and build output directories are editor artifacts and are not part of the interaction implementation.
