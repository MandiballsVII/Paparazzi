using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Carrete de la ronda: fotos sacadas y límite de disparos.
/// El álbum permanente del lobby es otro sistema.
/// </summary>
public class PlayerFilmRoll : MonoBehaviour
{
    [SerializeField]
    [Min(1)]
    [Tooltip("Fotos máximas del carrete esta ronda.")]
    int maxPhotos = 12;

    readonly List<PhotoShot> shots = new();
    int bonusMax;

    public event Action PhotosChanged;

    public IReadOnlyList<PhotoShot> Shots => shots;
    public int Count => shots.Count;
    public int MaxPhotos => Mathf.Max(1, maxPhotos + bonusMax);
    public int Remaining => Mathf.Max(0, MaxPhotos - shots.Count);
    public bool CanCapture => Remaining > 0;

    /// <summary>Compat UI: solo texturas.</summary>
    public IReadOnlyList<Texture2D> Photos
    {
        get
        {
            var list = new List<Texture2D>(shots.Count);
            for (int i = 0; i < shots.Count; i++)
            {
                if (shots[i] != null && shots[i].Texture != null)
                    list.Add(shots[i].Texture);
            }

            return list;
        }
    }

    public bool HasControversialActionShot
    {
        get
        {
            for (int i = 0; i < shots.Count; i++)
            {
                if (shots[i] != null && shots[i].IsControversialActionShot)
                    return true;
            }

            return false;
        }
    }

    public void AddPhoto(Texture2D photo)
    {
        if (photo == null)
            return;

        AddShot(new PhotoShot(photo, new PhotoEvaluation(), transform));
    }

    public bool AddShot(PhotoShot shot)
    {
        if (shot == null || shot.Texture == null)
            return false;
        if (!CanCapture)
            return false;

        shots.Add(shot);
        PhotosChanged?.Invoke();
        return true;
    }

    /// <summary>Carrete ampliado u otros bonus de máximo.</summary>
    public void AddMaxPhotos(int extra)
    {
        if (extra == 0)
            return;

        bonusMax = Mathf.Max(0, bonusMax + extra);
        PhotosChanged?.Invoke();
    }

    public void ResetForRound()
    {
        bonusMax = 0;
        Clear();
    }

    public static void ResetAllForNewRound()
    {
        PlayerFilmRoll[] rolls = FindObjectsByType<PlayerFilmRoll>(FindObjectsSortMode.None);
        for (int i = 0; i < rolls.Length; i++)
        {
            if (rolls[i] != null)
                rolls[i].ResetForRound();
        }
    }

    public void Clear()
    {
        for (int i = 0; i < shots.Count; i++)
        {
            if (shots[i] != null && shots[i].Texture != null)
                Destroy(shots[i].Texture);
        }

        shots.Clear();
        PhotosChanged?.Invoke();
    }

    void OnDestroy()
    {
        Clear();
    }
}
