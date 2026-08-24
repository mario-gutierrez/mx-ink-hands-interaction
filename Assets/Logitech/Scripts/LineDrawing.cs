using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class LineDrawing : MonoBehaviour
{
    private List<GameObject> _lines = new List<GameObject>();
    private LineRenderer _currentLine;
    private List<float> _currentLineWidths = new List<float>(); //list to store line widths

    [SerializeField] float _maxLineWidth = 0.01f;
    [SerializeField] float _minLineWidth = 0.0005f;

    [SerializeField] Material _material;

    [SerializeField] private Color _currentColor;
    [SerializeField] private Color highlightColor;
    [SerializeField] private float highlightThreshold = 0.01f;
    private readonly List<GameObject> _highlightedLines = new List<GameObject>();
    private readonly Dictionary<GameObject, Color> _cachedColors = new Dictionary<GameObject, Color>();
    private Vector3 _grabStartPosition;
    private Quaternion _grabStartRotation;
    private readonly Dictionary<GameObject, Vector3[]> _originalLinePositions = new Dictionary<GameObject, Vector3[]>();
    private GrabSource _grabSource;
    private GrabSource _highlightSource;

    [Header("Hand Grab")]
    [SerializeField] private OVRHand _leftHand;
    [SerializeField] private OVRSkeleton _leftHandSkeleton;
    [SerializeField] private OVRHand _rightHand;
    [SerializeField] private OVRSkeleton _rightHandSkeleton;

    private enum GrabSource
    {
        None,
        Stylus,
        Hand
    }
    public Color CurrentColor
    {
        get { return _currentColor; }
        set
        {
            _currentColor = value;
            Debug.Log("LineDrawing color: " + _currentColor.ToString());
        }
    }

    public float MaxLineWidth
    {
        get { return _maxLineWidth; }
        set { _maxLineWidth = value; }
    }

    private bool _lineWidthIsFixed = false;
    public bool LineWidthIsFixed
    {
        get { return _lineWidthIsFixed; }
        set { _lineWidthIsFixed = value; }
    }

    private bool _isDrawing = false;
    private bool _doubleTapDetected = false;

    [SerializeField]
    private float longPressDuration = 1.0f;
    private float buttonPressedTimestamp = 0;

    [SerializeField]
    private StylusHandler _stylusHandler;
    private Vector3 _previousLinePoint;
    private const float _minDistanceBetweenLinePoints = 0.0005f;

    private void Awake()
    {
        FindTrackedHands();
    }

    private void StartNewLine()
    {
        var gameObject = new GameObject("line");
        LineRenderer lineRenderer = gameObject.AddComponent<LineRenderer>();
        _currentLine = lineRenderer;
        _currentLine.positionCount = 0;
        _currentLine.material = _material;
        _currentLine.material.color = _currentColor;
        _currentLine.loop = false;
        _currentLine.startWidth = _minLineWidth;
        _currentLine.endWidth = _minLineWidth;
        _currentLine.useWorldSpace = true;
        _currentLine.alignment = LineAlignment.View;
        _currentLine.widthCurve = new AnimationCurve();
        _currentLineWidths = new List<float>();
        _currentLine.shadowCastingMode = ShadowCastingMode.Off;
        _currentLine.receiveShadows = false;
        _lines.Add(gameObject);
        _previousLinePoint = new Vector3(0, 0, 0);
    }

    private void AddPoint(Vector3 position, float width)
    {
        if (Vector3.Distance(position, _previousLinePoint) > _minDistanceBetweenLinePoints)
        {
            TriggerHaptics();
            _previousLinePoint = position;
            _currentLine.positionCount++;
            _currentLineWidths.Add(Math.Max(width * _maxLineWidth, _minLineWidth));
            _currentLine.SetPosition(_currentLine.positionCount - 1, position);

            //create a new AnimationCurve
            AnimationCurve curve = new AnimationCurve();

            //populate the curve with keyframes based on the widths list

            for (var i = 0; i < _currentLineWidths.Count; i++)
            {
                curve.AddKey(i / (float)(_currentLineWidths.Count - 1),
                 _currentLineWidths[i]);
            }

            //assign the curve to the widthCurve
            _currentLine.widthCurve = curve;
        }
    }

    private void RemoveLastLine()
    {
        GameObject lastLine = _lines[_lines.Count - 1];
        _lines.RemoveAt(_lines.Count - 1);

        Destroy(lastLine);
    }

    private void ClearAllLines()
    {
        foreach (var line in _lines)
        {
            Destroy(line);
        }
        _lines.Clear();
        _highlightedLines.Clear();
        _cachedColors.Clear();
        _originalLinePositions.Clear();
        _highlightSource = GrabSource.None;
        _grabSource = GrabSource.None;
    }

    private void TriggerHaptics()
    {
        const float dampingFactor = 0.6f;
        const float duration = 0.01f;
        float middleButtonPressure = _stylusHandler.CurrentState.cluster_middle_value * dampingFactor;
        ((VrStylusHandler)_stylusHandler).TriggerHapticPulse(middleButtonPressure, duration);
    }

    void Update()
    {
        float analogInput = Mathf.Max(_stylusHandler.CurrentState.tip_value, _stylusHandler.CurrentState.cluster_middle_value);

        if (analogInput > 0 && _stylusHandler.CanDraw())
        {
            if (_highlightedLines.Count > 0)
            {
                UnhighlightLines(_highlightSource == GrabSource.Stylus);
                _grabSource = GrabSource.None;
            }

            if (!_isDrawing)
            {
                StartNewLine();
                _isDrawing = true;
            }
            AddPoint(_stylusHandler.CurrentState.inkingPose.position, _lineWidthIsFixed ? 1.0f : analogInput);
            return;
        }
        else
        {
            _isDrawing = false;
        }

        //Undo by double tapping or clicking on cluster_back button on stylus
        if (_stylusHandler.CurrentState.cluster_back_double_tap_value ||
        _stylusHandler.CurrentState.cluster_back_value)
        {
            if (_lines.Count > 0 && !_doubleTapDetected)
            {
                _doubleTapDetected = true;
                buttonPressedTimestamp = Time.time;
                if (_highlightedLines.Count > 0)
                {
                    foreach (var highlightedLine in _highlightedLines)
                    {
                        _lines.Remove(highlightedLine);
                        Destroy(highlightedLine);
                    }
                    _highlightedLines.Clear();
                    _cachedColors.Clear();
                    _originalLinePositions.Clear();
                    _highlightSource = GrabSource.None;
                    _grabSource = GrabSource.None;
                    ((VrStylusHandler)_stylusHandler).TriggerHapticClick();
                    return;
                }
                else
                {
                    RemoveLastLine();
                    //haptic click when deleting last line
                    ((VrStylusHandler)_stylusHandler).TriggerHapticClick();
                    return;
                }
            }

            if (_lines.Count > 0 && Time.time >= (buttonPressedTimestamp + longPressDuration))
            {
                //haptic pulse when removing all lines
                ((VrStylusHandler)_stylusHandler).TriggerHapticPulse(1.0f, 0.1f);
                ClearAllLines();
                return;
            }
        }
        else
        {
            _doubleTapDetected = false;
        }

        var hasHandPose = TryGetFreeHandPose(out var handPose, out var handIsPinching);

        if (_grabSource == GrabSource.Stylus)
        {
            if (_stylusHandler.CurrentState.cluster_front_value)
            {
                MoveHighlightedLine(_stylusHandler.CurrentState.inkingPose);
                return;
            }

            StopGrabbingLine(true);
            return;
        }

        if (_grabSource == GrabSource.Hand)
        {
            if (hasHandPose && handIsPinching)
            {
                MoveHighlightedLine(handPose);
                return;
            }

            StopGrabbingLine(false);
            return;
        }

        var stylusLines = FindLinesWithinThreshold(_stylusHandler.CurrentState.inkingPose.position, out var stylusDistance);
        var handDistance = float.MaxValue;
        var handLines = hasHandPose ? FindLinesWithinThreshold(handPose.position, out handDistance) : new List<GameObject>();
        List<GameObject> selectedLines;
        GrabSource closestSource;
        if (_stylusHandler.CurrentState.cluster_front_value && stylusLines.Count > 0)
        {
            selectedLines = stylusLines;
            closestSource = GrabSource.Stylus;
        }
        else if (handIsPinching && handLines.Count > 0)
        {
            selectedLines = handLines;
            closestSource = GrabSource.Hand;
        }
        else
        {
            var handIsClosest = handLines.Count > 0 && handDistance < stylusDistance;
            selectedLines = handIsClosest ? handLines : stylusLines;
            closestSource = selectedLines.Count == 0 ? GrabSource.None :
                handIsClosest ? GrabSource.Hand : GrabSource.Stylus;
        }

        if (!MatchesHighlightedLines(selectedLines) || _highlightSource != closestSource)
        {
            UnhighlightLines(_highlightSource == GrabSource.Stylus);

            if (selectedLines.Count > 0)
            {
                HighlightLines(selectedLines, closestSource);
            }
        }

        if (_stylusHandler.CurrentState.cluster_front_value && _highlightSource == GrabSource.Stylus)
        {
            StartGrabbingLine(_stylusHandler.CurrentState.inkingPose, GrabSource.Stylus);
        }
        else if (handIsPinching && _highlightSource == GrabSource.Hand)
        {
            StartGrabbingLine(handPose, GrabSource.Hand);
        }
    }

    private List<GameObject> FindLinesWithinThreshold(Vector3 position, out float closestDistance)
    {
        var nearbyLines = new List<GameObject>();
        closestDistance = float.MaxValue;

        foreach (var line in _lines)
        {
            var lineRenderer = line.GetComponent<LineRenderer>();
            var lineIsNearby = false;
            for (var i = 0; i < lineRenderer.positionCount - 1; i++)
            {
                var point = FindNearestPointOnLineSegment(lineRenderer.GetPosition(i),
                    lineRenderer.GetPosition(i + 1), position);
                var distance = Vector3.Distance(point, position);

                if (distance >= highlightThreshold) continue;
                closestDistance = Mathf.Min(closestDistance, distance);
                lineIsNearby = true;
            }

            if (lineIsNearby)
            {
                nearbyLines.Add(line);
            }
        }

        return nearbyLines;
    }
    private Vector3 FindNearestPointOnLineSegment(Vector3 segStart, Vector3 segEnd, Vector3 point)
    {
        var segVec = segEnd - segStart;
        var segLen = segVec.magnitude;
        var segDir = segVec.normalized;

        var pointVec = point - segStart;
        var projLen = Vector3.Dot(pointVec, segDir);
        var clampedLen = Mathf.Clamp(projLen, 0f, segLen);

        return segStart + segDir * clampedLen;
    }

    private bool MatchesHighlightedLines(List<GameObject> lines)
    {
        if (_highlightedLines.Count != lines.Count) return false;
        foreach (var line in lines)
        {
            if (!_highlightedLines.Contains(line)) return false;
        }
        return true;
    }

    private void HighlightLines(List<GameObject> lines, GrabSource source)
    {
        _highlightSource = source;
        foreach (var line in lines)
        {
            _highlightedLines.Add(line);
            var lineRenderer = line.GetComponent<LineRenderer>();
            _cachedColors[line] = lineRenderer.material.color;
            lineRenderer.material.color = highlightColor;
        }
        if (source == GrabSource.Stylus)
        {
            ((VrStylusHandler)_stylusHandler).TriggerHapticClick();
        }
    }

    private void UnhighlightLines(bool triggerHaptics)
    {
        foreach (var line in _highlightedLines)
        {
            if (line && _cachedColors.TryGetValue(line, out var cachedColor))
            {
                line.GetComponent<LineRenderer>().material.color = cachedColor;
            }
        }
        _highlightedLines.Clear();
        _cachedColors.Clear();
        _highlightSource = GrabSource.None;
        if (triggerHaptics)
        {
            ((VrStylusHandler)_stylusHandler).TriggerHapticClick();
        }
    }

    private void StartGrabbingLine(Pose grabPose, GrabSource source)
    {
        if (_highlightedLines.Count == 0) return;
        _grabSource = source;
        _grabStartPosition = grabPose.position;
        _grabStartRotation = grabPose.rotation;

        _originalLinePositions.Clear();
        foreach (var line in _highlightedLines)
        {
            var lineRenderer = line.GetComponent<LineRenderer>();
            var positions = new Vector3[lineRenderer.positionCount];
            lineRenderer.GetPositions(positions);
            _originalLinePositions[line] = positions;
        }
        if (source == GrabSource.Stylus)
        {
            ((VrStylusHandler)_stylusHandler).TriggerHapticPulse(1.0f, 0.03f);
        }
    }

    private void StopGrabbingLine(bool triggerHaptics)
    {
        UnhighlightLines(triggerHaptics);
        _originalLinePositions.Clear();
        _grabSource = GrabSource.None;
    }

    private void MoveHighlightedLine(Pose grabPose)
    {
        if (_highlightedLines.Count == 0) return;
        var rotation = grabPose.rotation * Quaternion.Inverse(_grabStartRotation);

        foreach (var line in _highlightedLines)
        {
            var originalPositions = _originalLinePositions[line];
            var newPositions = new Vector3[originalPositions.Length];
            for (var i = 0; i < originalPositions.Length; i++)
            {
                newPositions[i] = rotation * (originalPositions[i] - _grabStartPosition) + grabPose.position;
            }

            line.GetComponent<LineRenderer>().SetPositions(newPositions);
        }
    }

    private void FindTrackedHands()
    {
        var skeletons = FindObjectsByType<OVRSkeleton>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var skeleton in skeletons)
        {
            var hand = skeleton.GetComponentInParent<OVRHand>();
            if (!hand)
            {
                hand = skeleton.GetComponent<OVRHand>();
            }

            switch (skeleton.GetSkeletonType())
            {
                case OVRSkeleton.SkeletonType.HandLeft:
                case OVRSkeleton.SkeletonType.XRHandLeft:
                    _leftHand ??= hand;
                    _leftHandSkeleton ??= skeleton;
                    break;
                case OVRSkeleton.SkeletonType.HandRight:
                case OVRSkeleton.SkeletonType.XRHandRight:
                    _rightHand ??= hand;
                    _rightHandSkeleton ??= skeleton;
                    break;
            }
        }
    }

    private bool TryGetFreeHandPose(out Pose pose, out bool isPinching)
    {
        var stylusIsOnRightHand = _stylusHandler.CurrentState.isOnRightHand;
        var hand = stylusIsOnRightHand ? _leftHand : _rightHand;
        var skeleton = stylusIsOnRightHand ? _leftHandSkeleton : _rightHandSkeleton;

        pose = default;
        isPinching = false;
        if (!hand || !hand.IsTracked || !hand.IsDataValid)
        {
            return false;
        }

        isPinching = hand.GetFingerIsPinching(OVRHand.HandFinger.Index);
        if (!TryGetPinchPose(skeleton, hand.transform, out pose))
        {
            pose = new Pose(hand.transform.position, hand.transform.rotation);
        }
        return true;
    }

    private bool TryGetPinchPose(OVRSkeleton skeleton, Transform fallbackRotation, out Pose pose)
    {
        pose = default;
        if (!skeleton || !skeleton.IsDataValid || skeleton.Bones == null)
        {
            return false;
        }

        var useOpenXrBones = skeleton.GetSkeletonType() == OVRSkeleton.SkeletonType.XRHandLeft ||
            skeleton.GetSkeletonType() == OVRSkeleton.SkeletonType.XRHandRight;
        var thumbTip = FindBone(skeleton, useOpenXrBones ? OVRSkeleton.BoneId.XRHand_ThumbTip : OVRSkeleton.BoneId.Hand_ThumbTip);
        var indexTip = FindBone(skeleton, useOpenXrBones ? OVRSkeleton.BoneId.XRHand_IndexTip : OVRSkeleton.BoneId.Hand_IndexTip);
        var wrist = FindBone(skeleton, useOpenXrBones ? OVRSkeleton.BoneId.XRHand_Wrist : OVRSkeleton.BoneId.Hand_WristRoot);

        if (!thumbTip || !indexTip)
        {
            return false;
        }

        pose = new Pose((thumbTip.position + indexTip.position) * 0.5f,
            wrist ? wrist.rotation : fallbackRotation.rotation);
        return true;
    }

    private Transform FindBone(OVRSkeleton skeleton, OVRSkeleton.BoneId boneId)
    {
        foreach (var bone in skeleton.Bones)
        {
            if (bone.Id == boneId)
            {
                return bone.Transform;
            }
        }
        return null;
    }
}
