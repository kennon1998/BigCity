using UnityEngine;

/// <summary>While a ticket is held, brings the right hand up in front of the chest with Unity's humanoid IK. The walk keeps playing underneath.</summary>
[RequireComponent(typeof(Animator))]
public class HoldPose : MonoBehaviour
{
    public HeldTicket held;
    [System.NonSerialized] public StationWork work;
    [System.NonSerialized] public PaperRoute paper;
    [System.NonSerialized] public FibJob fib;
    Animator animator;
    float weight;

    void Awake() => animator = GetComponent<Animator>();

    void OnAnimatorIK(int layer)
    {
        if (paper != null && paper.ArmTarget(transform, animator.GetBoneTransform(HumanBodyBones.Neck), out var throwHand))
        {
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0);
            animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0);
            animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 1);
            animator.SetIKPosition(AvatarIKGoal.RightHand, throwHand);
            return;
        }
        bool carrying = (work != null && work.Carrying) || (fib != null && fib.Carrying);
        weight = Mathf.MoveTowards(weight, carrying || (held != null && held.Holding) ? 1f : 0f, Time.deltaTime * 4f);
        animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, carrying ? weight : 0);
        animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, weight);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, carrying ? 0 : weight * .8f);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, weight);
        if (weight <= 0f) return;
        var t = transform;
        var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        if (carrying)
        {
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            var center = (chest != null ? chest.position : neck.position - t.up * .2f) - t.up * .2f + t.forward * .4f;
            animator.SetIKPosition(AvatarIKGoal.LeftHand, center - t.right * .23f - t.up * .06f);
            animator.SetIKPosition(AvatarIKGoal.RightHand, center + t.right * .23f - t.up * .06f);
            animator.SetIKHintPosition(AvatarIKHint.RightElbow, center + t.right * .42f - t.forward * .25f);
            return;
        }
        var target = neck.position + t.forward * .34f + t.right * .13f - t.up * .34f;
        animator.SetIKPosition(AvatarIKGoal.RightHand, target);
        animator.SetIKRotation(AvatarIKGoal.RightHand, Quaternion.LookRotation(t.forward, t.up) * Quaternion.Euler(-20f, 0f, -80f));
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, neck.position + t.right * .42f - t.up * .5f - t.forward * .08f);
    }
}
