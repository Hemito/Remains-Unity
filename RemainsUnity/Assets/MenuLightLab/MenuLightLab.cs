using UnityEngine;
using UnityEngine.UI;

namespace Remains.Experiments
{
    public sealed class MenuLightLab : MonoBehaviour
    {
        readonly Remains.Presentation.CampAnimation animationCycle = new Remains.Presentation.CampAnimation();
        [InspectorName("Фон")] public RawImage Background;
        [InspectorName("Камера")] public Camera MenuCamera;
        [InspectorName("Перемещаемые блоки")] public RectTransform[] Panels;
        Material lighting;
        Vector4 initialSource;
        RectTransform dragging;
        Vector2 startMouse, startPanel;
        Vector2[] initial;
        static readonly int Source = Shader.PropertyToID("_Source");
        bool paused;

        void Start()
        {
            lighting = new Material(Background.material);
            Background.material = lighting;
            initialSource = lighting.GetVector(Source);
            initial = System.Array.ConvertAll(Panels, panel => panel.anchoredPosition);
            if (!Application.isEditor)
            {
                lighting.SetFloat("_Power",Remains.Presentation.CampAnimation.FirePower);
                Application.targetFrameRate = 60;
                if (Application.isBatchMode && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-checkMenuFire") >= 0)
                    StartCoroutine(MenuFireCheck.Run(MenuCamera));
            }
        }

        void OnDestroy()
        {
            if (lighting != null) Destroy(lighting);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape) && !Application.isEditor) Application.Quit();
            if (Input.GetKeyDown(KeyCode.Space)) paused = !paused;
            if (!paused)
            {
                double step = Application.isBatchMode ? 1.0/FireCycle.Fps : Time.unscaledDeltaTime;
                animationCycle.Advance(lighting,step,lighting.GetFloat("_Power")>0);
            }
            if (Input.GetKeyDown(KeyCode.R))
            {
                dragging = null;
                for (int i=0; i<Panels.Length; i++) Panels[i].anchoredPosition = initial[i];
                lighting.SetVector(Source, initialSource);
            }
            if (Input.GetKeyDown(KeyCode.S)) Toggle("_Shadows");
            if (Input.GetKeyDown(KeyCode.P)) Toggle("_ShowPonies");
            if (Input.GetKeyDown(KeyCode.K)) Toggle("_ShowPot");
            if (Input.GetKeyDown(KeyCode.D)) Toggle("_Rain");
            if (Input.GetKeyDown(KeyCode.L)) Toggle("_Lightning");
            if (Input.GetKeyDown(KeyCode.F))
            {
                bool ignite = lighting.GetFloat("_Power") <= 0;
                if (ignite) lighting.SetVector(Source,initialSource);
                lighting.SetFloat("_Power",ignite ? Remains.Presentation.CampAnimation.FirePower : 0);
                lighting.SetFloat("_Original",0);
            }
            if (Input.GetKeyDown(KeyCode.B)) Toggle("_Original");
            Vector2 mouse = Input.mousePosition;
            if (Input.GetMouseButton(1) || Input.mouseScrollDelta.y != 0)
            {
                Vector4 light = lighting.GetVector(Source);
                var rect = Background.rectTransform;
                if (Input.GetMouseButton(1) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,mouse,MenuCamera,out var point))
                {
                    Vector2 uv = Rect.PointToNormalized(rect.rect,point);
                    light.x = uv.x;
                    light.y = Mathf.Min(.33f,uv.y);
                }
                light.z = Mathf.Clamp(light.z+Input.mouseScrollDelta.y*4,5,150);
                lighting.SetVector(Source,light);
            }
            if (Input.GetMouseButtonDown(0))
            {
                foreach (var panel in Panels)
                {
                    if (!RectTransformUtility.RectangleContainsScreenPoint(panel,mouse,MenuCamera)) continue;
                    dragging = panel;
                    startMouse = mouse;
                    startPanel = panel.anchoredPosition;
                    break;
                }
            }
            if (!Input.GetMouseButton(0)) dragging = null;
            if (dragging != null)
                dragging.anchoredPosition = startPanel+(mouse-startMouse)/Background.canvas.scaleFactor;
        }

        void Toggle(string property) => lighting.SetFloat(property,1-lighting.GetFloat(property));
    }
}
