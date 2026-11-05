using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>People who come in, queue at the register, wait at pickup and leave. They walk set paths through the dining room, so no navigation data is needed.</summary>
public sealed class FibCustomers
{
    public enum Mood { Walking, Queueing, Ordering, WaitingForFood, Leaving }

    public sealed class Customer
    {
        public GameObject Body;
        public Animator Animator;
        public FibOrder Order;
        public Mood State;
        public float Patience, PatienceFull;
        public readonly List<Vector3> Path = new List<Vector3>();
        public TextMeshPro Bubble;
        public bool FacingCounter;
    }

    const float WalkSpeed = 2.3f, TurnSpeed = 360f, QueueGap = .82f;
    public const int MostAtOnce = 7, LongestQueue = 5;      // five fit between the rails before the tables begin
    public const float PickupSpread = 1.1f;
    // Local to the restaurant, x east and y toward the front, as in build_fries_in_bag.py.
    static readonly Vector2 Outside = new Vector2(0, 3), DoorIn = new Vector2(0, -1.5f), Aisle = new Vector2(0, -11.4f), QueueEnd = new Vector2(5.6f, -11.2f),
        Register = new Vector2(6, -14.7f), Pickup = new Vector2(-3.4f, -14.7f);

    static readonly Color[] Shirts = { new Color(.62f, .16f, .14f), new Color(.14f, .3f, .56f), new Color(.2f, .42f, .24f), new Color(.72f, .62f, .3f), new Color(.25f, .25f, .28f), new Color(.8f, .8f, .78f), new Color(.5f, .25f, .5f), new Color(.85f, .45f, .18f) };
    static readonly Color[] Trousers = { new Color(.16f, .2f, .36f), new Color(.24f, .24f, .26f), new Color(.5f, .42f, .3f), new Color(.1f, .1f, .12f), new Color(.34f, .38f, .46f) };
    static readonly Color[] Skins = { Color.white, new Color(.92f, .85f, .8f), new Color(.72f, .6f, .52f), new Color(.5f, .4f, .34f), new Color(.36f, .28f, .24f) };
    static readonly Color[] Hair = { Color.white, new Color(2.1f, 1.6f, 1.1f), new Color(.5f, .5f, .5f), new Color(3.2f, 2.4f, 1.3f) };

    public readonly List<Customer> All = new List<Customer>();
    readonly Vector3 origin;
    readonly float floor;
    readonly GameObject[] players;
    readonly RuntimeAnimatorController controller;
    readonly System.Random random = new System.Random();
    readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
    readonly Transform parent;
    readonly GameObject[] models;
    readonly Dictionary<string, Material> clothes = new Dictionary<string, Material>();
    int nextNumber = 1;

    public FibCustomers(Transform parent, Vector3 origin, float floor, GameObject[] players)
    {
        this.parent = parent;
        this.origin = origin;
        this.floor = floor;
        this.players = players;
        controller = players[0].GetComponent<Animator>().runtimeAnimatorController;
        models = new[] { Resources.Load<GameObject>("Npc/Customer_Male"), Resources.Load<GameObject>("Npc/Customer_Female") };
    }

    Vector3 World(Vector2 local) => new Vector3(origin.x + local.x, floor, origin.z + local.y);

    public Customer ArriveNext(int served)
    {
        if (All.Count >= MostAtOnce || InQueue >= LongestQueue) return null;
        int look = random.Next(2);
        // shortcut: without the low-poly customer models a player copy stands in, at far higher triangle cost. Run blender/scripts/build_customers.py to make them.
        var source = models[look] != null ? models[look] : players[Mathf.Min(look, players.Length - 1)];
        var body = Object.Instantiate(source, World(Outside), Quaternion.Euler(0, 180, 0), parent);
        body.name = "Fib_Customer";
        body.SetActive(true);
        foreach (var pose in body.GetComponents<HoldPose>()) Object.Destroy(pose);
        float size = .95f + (float)random.NextDouble() * .1f;
        body.transform.localScale = new Vector3(size * (.96f + (float)random.NextDouble() * .1f), size, size);
        Dress(body, look);
        var animator = body.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        var customer = new Customer { Body = body, Animator = animator, State = Mood.Walking, Order = FibRules.RandomOrder(random, nextNumber++, served) };
        customer.PatienceFull = customer.Patience = FibRules.QueuePatience;
        customer.Bubble = Bubble(body.transform);
        All.Add(customer);
        customer.Path.Add(World(DoorIn));
        customer.Path.Add(World(Aisle));
        customer.Path.Add(World(QueueEnd));
        customer.Path.Add(QueueSpot(All.FindAll(c => c.State != Mood.WaitingForFood && c.State != Mood.Leaving).Count - 1));
        return customer;
    }

    int InQueue => All.FindAll(c => c.State == Mood.Walking || c.State == Mood.Queueing || c.State == Mood.Ordering).Count;

    Vector3 QueueSpot(int place) => World(Register + Vector2.up * (place * QueueGap));

    void Dress(GameObject body, int look)
    {
        var shirt = Shirts[random.Next(Shirts.Length)];
        var trousers = Trousers[random.Next(Trousers.Length)];
        var skin = Skins[random.Next(Skins.Length)];
        var hair = Hair[random.Next(Hair.Length)];
        bool hood = random.NextDouble() < .55;
        var wardrobe = players[Mathf.Min(look, players.Length - 1)].GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var part in body.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            string name = part.name;
            // The models carry no textures of their own; they wear the matching part of the player they were made from.
            string piece = name.Substring(name.LastIndexOf('_') + 1);
            foreach (var worn in wardrobe)
                if (worn.name.EndsWith("_" + piece)) { part.sharedMaterials = worn.sharedMaterials; break; }
            if (name.Contains("Hood") && !hood) { part.gameObject.SetActive(false); continue; }
            Color color = Color.white;
            if (name.Contains("Shirt") || name.Contains("Hood")) { UseCloth(part, "shirt"); color = shirt; }
            else if (name.Contains("Pants")) { UseCloth(part, "pants"); color = trousers; }
            else if (name.Contains("Body")) color = skin;
            else if (name.Contains("Hair")) color = hair;
            else if (name.Contains("Eyes") || name.Contains("Lashes")) continue;
            part.GetPropertyBlock(tint);
            tint.SetColor("_BaseColor", color);
            part.SetPropertyBlock(tint);
        }
    }

    // Plain cloth textures take a tint well, where the player's dyed hoodie would not.
    void UseCloth(SkinnedMeshRenderer part, string kind)
    {
        if (!clothes.TryGetValue(kind, out var material))
        {
            var map = Resources.Load<Texture2D>("Npc/cloth_" + kind);
            if (map == null) return;
            material = new Material(part.sharedMaterial) { name = "Fib_customer_" + kind };
            material.SetTexture("_BaseMap", map);
            clothes[kind] = material;
        }
        var slots = part.sharedMaterials;
        for (int i = 0; i < slots.Length; i++) slots[i] = material;
        part.sharedMaterials = slots;
    }

    static TextMeshPro Bubble(Transform body)
    {
        var go = new GameObject("Bubble", typeof(TextMeshPro));
        go.transform.SetParent(body, false);
        go.transform.localPosition = new Vector3(0, 2.05f, 0);
        var text = go.GetComponent<TextMeshPro>();
        text.rectTransform.sizeDelta = new Vector2(2.4f, .7f);
        text.fontSize = 1.6f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.outlineWidth = .2f;
        text.outlineColor = Color.black;
        go.SetActive(false);
        return text;
    }

    /// <summary>First in line and standing at the register, ready to be served.</summary>
    public Customer AtRegister => All.Find(c => c.State == Mood.Ordering);

    public Customer WaitingFor(FibOrder order) => All.Find(c => c.Order == order && c.State == Mood.WaitingForFood && c.Path.Count == 0);

    public void TookOrder(Customer customer)
    {
        customer.State = Mood.WaitingForFood;
        customer.PatienceFull = customer.Patience = FibRules.FoodPatience;
        customer.FacingCounter = false;
        customer.Path.Clear();
        customer.Path.Add(World(new Vector2(5.6f, -11.2f)));
        customer.Path.Add(World(new Vector2(-3f, -11.2f)));
        customer.Path.Add(PickupSpot(customer));
        Reshuffle();
    }

    Vector3 PickupSpot(Customer customer)
    {
        int place = All.FindAll(c => c.State == Mood.WaitingForFood && c != customer).Count;
        return World(Pickup + new Vector2(-place * PickupSpread, (place % 2) * .5f));
    }

    public void SendHome(Customer customer)
    {
        customer.State = Mood.Leaving;
        customer.FacingCounter = false;
        customer.Bubble.gameObject.SetActive(false);
        customer.Path.Clear();
        customer.Path.Add(World(new Vector2(customer.Body.transform.position.x - origin.x, -11.2f)));
        customer.Path.Add(World(Aisle));
        customer.Path.Add(World(DoorIn));
        customer.Path.Add(World(Outside));
        Reshuffle();
    }

    public void SendEveryoneHome()
    {
        foreach (var customer in All) if (customer.State != Mood.Leaving) SendHome(customer);
    }

    public bool AnyNearDoor(float reach)
    {
        var door = World(new Vector2(0, 0));
        foreach (var customer in All)
            if (Vector3.Distance(customer.Body.transform.position, door) < reach) return true;
        return false;
    }

    // Everyone in the queue steps up when someone leaves it.
    void Reshuffle()
    {
        int place = 0;
        foreach (var customer in All)
        {
            if (customer.State != Mood.Walking && customer.State != Mood.Queueing && customer.State != Mood.Ordering) continue;
            var spot = QueueSpot(place++);
            if (customer.Path.Count > 0) customer.Path[customer.Path.Count - 1] = spot;
            else { customer.Path.Add(spot); customer.State = Mood.Walking; customer.FacingCounter = false; }
        }
    }

    /// <summary>Moves everyone along. Returns those who just gave up waiting, for the job to settle.</summary>
    public List<Customer> Tick(float deltaTime, Vector3 viewer)
    {
        var gaveUp = new List<Customer>();
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var customer = All[i];
            float speed = 0;
            if (customer.Path.Count > 0)
            {
                var transform = customer.Body.transform;
                var target = customer.Path[0];
                var to = target - transform.position;
                to.y = 0;
                float step = WalkSpeed * deltaTime;
                if (to.magnitude <= step)
                {
                    transform.position = target;
                    customer.Path.RemoveAt(0);
                }
                else
                {
                    transform.position += to.normalized * step;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), TurnSpeed * deltaTime);
                    speed = WalkSpeed;
                }
            }
            else if (customer.State == Mood.Leaving)
            {
                Object.Destroy(customer.Body);
                All.RemoveAt(i);
                continue;
            }
            else if (customer.State == Mood.Walking)
            {
                customer.State = Mood.Queueing;
            }
            else
            {
                // Face the counter, which is toward the back of the building.
                customer.Body.transform.rotation = Quaternion.RotateTowards(customer.Body.transform.rotation, Quaternion.Euler(0, 180, 0), TurnSpeed * deltaTime);
            }
            if (customer.Animator != null) customer.Animator.SetFloat("Speed", speed, .1f, deltaTime);
            if (customer.State == Mood.Leaving) continue;

            if (customer.State == Mood.Queueing && customer.Path.Count == 0 && IsFirstInLine(customer)) customer.State = Mood.Ordering;
            customer.Patience -= deltaTime;
            UpdateBubble(customer, viewer);
            if (customer.Patience <= 0) gaveUp.Add(customer);
        }
        return gaveUp;
    }

    bool IsFirstInLine(Customer customer)
    {
        foreach (var other in All)
        {
            if (other.State != Mood.Walking && other.State != Mood.Queueing && other.State != Mood.Ordering) continue;
            return other == customer;
        }
        return false;
    }

    static void UpdateBubble(Customer customer, Vector3 viewer)
    {
        float share = Mathf.Clamp01(customer.Patience / customer.PatienceFull);
        bool show = customer.State == Mood.Ordering || customer.State == Mood.WaitingForFood;
        var bubble = customer.Bubble;
        if (bubble.gameObject.activeSelf != show) bubble.gameObject.SetActive(show);
        if (!show) return;
        bubble.text = customer.State == Mood.Ordering ? "ORDER?" : $"#{customer.Order.Number}";
        bubble.color = Color.Lerp(new Color(1f, .3f, .22f), new Color(.5f, 1f, .6f), share);
        var look = bubble.transform.position - viewer;
        look.y = 0;
        if (look.sqrMagnitude > .001f) bubble.transform.rotation = Quaternion.LookRotation(look);
    }

    public void Clear()
    {
        foreach (var customer in All) Object.Destroy(customer.Body);
        All.Clear();
    }

    public void DestroyMaterials()
    {
        foreach (var material in clothes.Values) Object.Destroy(material);
        clothes.Clear();
    }
}
