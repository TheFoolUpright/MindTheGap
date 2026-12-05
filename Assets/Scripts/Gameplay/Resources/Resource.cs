
using UnityEngine;

public enum ResourceType
{
    Cube = 0,
    Pyramid = 1
}

public class Resource : MonoBehaviour
{
    [SerializeField]
    private ResourceType resourceType;

    public ResourceType Type => resourceType;
}
