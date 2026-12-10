using UnityEngine;

namespace ImperialRome
{
    /// Lightweight ambient NPC: idles in place, or strolls inside a leash radius around its spawn point,
    /// following the ground and turning away from walls. Sleeps when far from the camera.
    public class CrowdAgent : MonoBehaviour
    {
        public bool walker;
        public float speed = 1.3f;
        public float leash = 14f;
        public float activeDistance = 90f;

        Vector3 home;
        Animator anim;
        float yawTarget, nextThink;
        static Transform cam;

        void Start()
        {
            home = transform.position;
            yawTarget = transform.eulerAngles.y;
            anim = GetComponentInChildren<Animator>();
            if (anim != null)
            {
                anim.cullingMode = AnimatorCullingMode.CullCompletely;
                anim.speed = Random.Range(0.85f, 1.15f) * (walker ? speed / 1.3f : 1f);
                var st = anim.GetCurrentAnimatorStateInfo(0);
                anim.Play(st.fullPathHash, 0, Random.value);
            }
        }

        void Update()
        {
            if (!walker) return;
            if (cam == null && Camera.main != null) cam = Camera.main.transform;
            if (cam != null && (cam.position - transform.position).sqrMagnitude > activeDistance * activeDistance) return;

            float dt = Time.deltaTime;
            if (Time.time > nextThink)
            {
                nextThink = Time.time + Random.Range(0.4f, 0.8f);
                Vector3 eye = transform.position + Vector3.up * 1.0f;
                Vector3 toHome = home - transform.position; toHome.y = 0f;
                if (Physics.SphereCast(eye, 0.3f, transform.forward, out _, 1.6f))
                    yawTarget = transform.eulerAngles.y + Random.Range(110f, 250f);
                else if (toHome.magnitude > leash)
                    yawTarget = Quaternion.LookRotation(toHome).eulerAngles.y + Random.Range(-30f, 30f);
                else if (Random.value < 0.08f)
                    yawTarget += Random.Range(-40f, 40f);
            }
            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, yawTarget, 120f * dt);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Vector3 next = transform.position + transform.forward * speed * dt;
            if (Physics.Raycast(next + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 3f))
            {
                if (hit.normal.y < 0.75f) { yawTarget += 180f; return; }   // steps/edges: turn back
                next.y = hit.point.y;
            }
            transform.position = next;
        }
    }
}
