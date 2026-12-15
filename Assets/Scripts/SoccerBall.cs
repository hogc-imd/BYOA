using System;
using UnityEngine;
using UnityEngine.AI;

public class SoccerBall : MonoBehaviour
{
    public Avatar playerAttached;

    [NonSerialized]
    public Vector3 originalPosition;

    private void Start()
    {
        originalPosition = transform.position;
    }
}
