using UnityEngine;

/// <summary>While a ticket is held, brings the right hand up in front of the chest with Unity's humanoid IK. The walk keeps playing underneath.</summary>
[RequireComponent(typeof(Animator))]
public class HoldPose : MonoBehaviour
{
    public HeldTicket held;
    Animator animator;
    float weight;

    void Awake() => animator = GetComponent<Animator>();

    void OnAnimatorIK(int layer)
    {
        weight = Mathf.MoveTowards(weight, held != null && held.Holding ? 1f : 0f, Time.deltaTime * 4f);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, weight);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, weight * .8f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, weight);
        if (weight <= 0f) return;
        var t = transform;
        var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        var target = neck.position + t.forward * .34f + t.right * .13f - t.up * .34f;
        animator.SetIKPosition(AvatarIKGoal.RightHand, target);
        animator.SetIKRotation(AvatarIKGoal.RightHand, Quaternion.LookRotation(t.forward, t.up) * Quaternion.Euler(-20f, 0f, -80f));
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, neck.position + t.right * .42f - t.up * .5f - t.forward * .08f);
    }
}
