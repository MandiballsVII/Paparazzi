using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Agarre cooperativo local: mass &lt;= maxGrabMass * holders.
/// Pose = media de los puntos de hold de cada jugador.
/// </summary>
[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class CarryableProp : MonoBehaviour
{
    struct Sample
    {
        public PlayerGrab grab;
        public Vector3 position;
        public Quaternion rotation;
        public int frame;
    }

    Rigidbody body;
    readonly HashSet<PlayerGrab> holders = new();
    readonly List<Sample> samples = new();
    bool wasKinematic;
    bool usedGravity;
    bool carrying;

    public int HolderCount => holders.Count;
    public float Mass => body != null ? body.mass : 0f;

    void Awake()
    {
        TryGetComponent(out body);
    }

    public bool CanAcceptGrab(float maxGrabMassPerPlayer)
    {
        if (body == null && !TryGetComponent(out body))
            return false;
        if (maxGrabMassPerPlayer <= 0f)
            return false;
        return body.mass <= maxGrabMassPerPlayer * (holders.Count + 1);
    }

    public static bool CanAcceptGrab(Rigidbody rb, float maxGrabMassPerPlayer, int currentHolders)
    {
        if (rb == null || maxGrabMassPerPlayer <= 0f)
            return false;
        return rb.mass <= maxGrabMassPerPlayer * (currentHolders + 1);
    }

    public bool TryRegister(PlayerGrab grab, float maxGrabMassPerPlayer)
    {
        if (grab == null || !CanAcceptGrab(maxGrabMassPerPlayer))
            return false;

        if (!holders.Add(grab))
            return true;

        if (holders.Count == 1)
            BeginCarry();

        return true;
    }

    public void Unregister(PlayerGrab grab, Vector3 throwImpulse)
    {
        if (grab == null)
            return;

        holders.Remove(grab);
        for (int i = samples.Count - 1; i >= 0; i--)
        {
            if (samples[i].grab == grab)
                samples.RemoveAt(i);
        }

        if (holders.Count == 0)
            EndCarry(throwImpulse);
        else if (throwImpulse.sqrMagnitude > 0.0001f && body != null && carrying)
        {
            // Con otros holders el cuerpo sigue kinematic: impulso al soltar el último.
        }
    }

    public void SubmitHoldPose(PlayerGrab grab, Vector3 position, Quaternion rotation)
    {
        if (grab == null || !holders.Contains(grab))
            return;

        int frame = Time.frameCount;
        for (int i = 0; i < samples.Count; i++)
        {
            if (samples[i].grab != grab)
                continue;
            samples[i] = new Sample
            {
                grab = grab,
                position = position,
                rotation = rotation,
                frame = frame
            };
            return;
        }

        samples.Add(new Sample
        {
            grab = grab,
            position = position,
            rotation = rotation,
            frame = frame
        });
    }

    void LateUpdate()
    {
        if (!carrying || holders.Count == 0 || body == null)
            return;

        int frame = Time.frameCount;
        Vector3 sumPos = Vector3.zero;
        Vector3 sumFwd = Vector3.zero;
        Vector3 sumUp = Vector3.zero;
        int count = 0;

        for (int i = 0; i < samples.Count; i++)
        {
            Sample s = samples[i];
            if (s.frame != frame || s.grab == null || !holders.Contains(s.grab))
                continue;
            sumPos += s.position;
            sumFwd += s.rotation * Vector3.forward;
            sumUp += s.rotation * Vector3.up;
            count++;
        }

        if (count == 0)
            return;

        Vector3 pos = sumPos / count;
        if (sumFwd.sqrMagnitude < 0.0001f)
            sumFwd = transform.forward;
        if (sumUp.sqrMagnitude < 0.0001f)
            sumUp = Vector3.up;
        Quaternion rot = Quaternion.LookRotation(sumFwd.normalized, sumUp.normalized);

        body.MovePosition(pos);
        body.MoveRotation(rot);
        body.transform.SetPositionAndRotation(pos, rot);
    }

    void BeginCarry()
    {
        if (body == null || carrying)
            return;

        wasKinematic = body.isKinematic;
        usedGravity = body.useGravity;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = true;
        carrying = true;
    }

    void EndCarry(Vector3 throwImpulse)
    {
        if (body == null)
        {
            carrying = false;
            return;
        }

        bool revivedPlayer = TryGetComponent(out PlayerHealth health) && !health.IsDead;
        if (revivedPlayer)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }
        else
        {
            body.isKinematic = wasKinematic;
            body.useGravity = usedGravity;
            if (!body.isKinematic && throwImpulse.sqrMagnitude > 0f)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.AddForce(throwImpulse, ForceMode.Impulse);
            }
        }

        carrying = false;
        samples.Clear();
    }

    void OnDisable()
    {
        holders.Clear();
        samples.Clear();
        if (carrying)
            EndCarry(Vector3.zero);
    }
}
