using System.Collections.Generic;

namespace RVReducerDesignApp
{
    /// <summary>
    /// Narrow project-state bridge for the private shaft-design runtime fields.
    /// Keeps allShafts/currentShaft/shaftIdCounter together without changing
    /// the shaft drawing or calculation behavior.
    /// </summary>
    public partial class CTANGirderPage
    {
        internal sealed class ProjectShaftState
        {
            public Shaft? CurrentShaft { get; init; }
            public List<Shaft> AllShafts { get; init; } = new List<Shaft>();
            public int ShaftIdCounter { get; init; }
            public int CurrentAllIndex { get; init; } = -1;
        }

        internal ProjectShaftState CaptureProjectShaftState()
        {
            int currentAllIndex = -1;
            if (currentShaft != null && allShafts != null)
            {
                for (int i = 0; i < allShafts.Count; i++)
                {
                    if (ReferenceEquals(allShafts[i], currentShaft))
                    {
                        currentAllIndex = i;
                        break;
                    }
                }
            }

            return new ProjectShaftState
            {
                CurrentShaft = currentShaft,
                AllShafts = allShafts != null ? new List<Shaft>(allShafts) : new List<Shaft>(),
                ShaftIdCounter = shaftIdCounter,
                CurrentAllIndex = currentAllIndex
            };
        }

        internal void RestoreProjectShaftState(ProjectShaftState state)
        {
            if (state == null)
            {
                allShafts = new List<Shaft>();
                currentShaft = null;
                shaftIdCounter = 0;
                // 恢复/激活不是用户模型修改：只刷新呈现，绝不触发 ModelChanged。
                RefreshWorkspaceDrawing();
                return;
            }

            allShafts = state.AllShafts != null
                ? new List<Shaft>(state.AllShafts)
                : new List<Shaft>();

            if (state.CurrentAllIndex >= 0 && state.CurrentAllIndex < allShafts.Count)
            {
                currentShaft = allShafts[state.CurrentAllIndex];
            }
            else
            {
                currentShaft = state.CurrentShaft;
            }

            shaftIdCounter = state.ShaftIdCounter < 0 ? 0 : state.ShaftIdCounter;
            // 恢复/激活不是用户模型修改：只刷新呈现，绝不触发 ModelChanged。
            RefreshWorkspaceDrawing();
        }
    }
}
