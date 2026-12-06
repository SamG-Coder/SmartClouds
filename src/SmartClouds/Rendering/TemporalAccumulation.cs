using System.Numerics;

namespace SmartClouds.Rendering;

/// <summary>
/// Decides how much of the previous frames the path-traced image may keep.
/// <para>
/// A path-traced frame is a noisy estimate; averaging many of them gives a clean picture. While
/// nothing changes (simulation paused, camera still) every frame is another sample of the same
/// sky, so the average simply keeps improving. While clouds or the camera move, old frames go
/// stale, so only the last few are kept: enough to hide the noise, short enough not to smear.
/// </para>
/// </summary>
internal sealed class TemporalAccumulation
{
    /// <summary>Frames averaged while the sky or the camera is moving.</summary>
    private const float MovingHistoryLength = 16f;

    /// <summary>Upper limit when nothing moves; beyond this more frames make no visible difference.</summary>
    private const float StillHistoryLength = 4096f;

    private SceneUniforms _previousScene;
    private bool _hasPrevious;
    private float _historyLength;
    private uint _frameNumber;

    /// <summary>Forget everything accumulated so far (the history image is no longer usable).</summary>
    public void Invalidate()
    {
        _hasPrevious = false;
        _historyLength = 0f;
    }

    /// <summary>Advances by one frame and returns the temporal uniforms for it.</summary>
    /// <param name="scene">The frame about to be drawn.</param>
    /// <param name="cloudMotion">How far the clouds moved since the previous frame, in metres.</param>
    public TemporalUniforms Next(in SceneUniforms scene, Vector3 cloudMotion)
    {
        if (!_hasPrevious)
        {
            _historyLength = 0f;
            _previousScene = scene; // no previous camera: pretend it has not moved
        }
        else
        {
            bool still = SceneUniforms.Identical(in scene, in _previousScene);
            _historyLength = Math.Min(_historyLength + 1f, still ? StillHistoryLength : MovingHistoryLength);
        }

        var temporal = new TemporalUniforms
        {
            PreviousCameraPosition = _previousScene.CameraPosition,
            PreviousCameraRight = _previousScene.CameraRight,
            PreviousCameraUp = _previousScene.CameraUp,
            PreviousCameraForward = _previousScene.CameraForward,
            CloudMotion = new Vector4(cloudMotion, 0f),

            // A running average over n earlier frames gives the new one a weight of 1 / (n + 1).
            Temporal = new Vector4(1f / (_historyLength + 1f), _frameNumber, 0f, 0f),
        };

        _previousScene = scene;
        _hasPrevious = true;
        _frameNumber++;
        return temporal;
    }
}
