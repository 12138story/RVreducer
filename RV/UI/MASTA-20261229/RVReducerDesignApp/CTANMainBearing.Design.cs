using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace RVReducerDesignApp
{
    public partial class CTANMainBearing
    {
        private const int MainBearingInputCount = 12;
        private const int MainBearingOutputCount = 30;

        private static readonly string[] sMainBearingInputKeys = new[]
        {
            "Fx", "Fy", "Fz", "Mx", "My", "Mz", "作用点的Z轴坐标",
            "轴承转速", "主轴许用弯曲正应力", "主轴许用剪应力", "轴承设计寿命", "主轴承类型"
        };

        // 预览只保存在当前会话。重开工程后，参数可以继续编辑，推荐状态需要重新确认。
        private sealed record InputState(CTANBearing? Left, CTANBearing? Right,
            (CTANDouble Field, double Value)[] Fields)
        {
            internal bool Matches(InputState other) =>
                ReferenceEquals(Left, other.Left) && ReferenceEquals(Right, other.Right)
                && Fields.SequenceEqual(other.Fields);
        }

        private sealed record Proposal(InputState Before, double[] Inputs, double[] Output);
        private Proposal? pending;
        private InputState? applied;
        private InputState? observed;
        private string notice = "";
        private bool applying;
        private bool notifying;

        internal event Action? MainDesignChanged;
        internal double[]? PendingRecommendation => pending?.Output.ToArray();
        internal bool IsMainRecommendationCurrent => applied != null;
        internal string MainDesignStatus => !string.IsNullOrEmpty(notice) ? notice
            : pending != null ? "推荐待应用，当前轴承未改变"
            : applied != null ? "已应用推荐，单侧寿命请分别校核"
            : observed?.Left != null || observed?.Right != null ? "已有主轴承参数，待校核"
            : "请填写设计条件，或选择左、右主轴承手动选型";

        private InputState ReadDesign()
        {
            var left = GetMainBearingSide(true);
            var right = GetMainBearingSide(false);
            var fields = sMainBearingInputKeys.Select(k => mDataStorageDict[k])
                .Concat(left?.mDataStorageDict.Values.AsEnumerable() ?? Enumerable.Empty<CTANDouble>())
                .Concat(right?.mDataStorageDict.Values.AsEnumerable() ?? Enumerable.Empty<CTANDouble>());
            return new InputState(left, right, fields.Select(f => (f, f.Value)).ToArray());
        }

        private void Observe(InputState next)
        {
            if (observed != null)
                foreach (var item in observed.Fields)
                    item.Field.PropertyChanged -= OnDesignEdit;
            observed = next;
            foreach (var item in next.Fields)
                item.Field.PropertyChanged += OnDesignEdit;
        }

        private void InitializeMainDesignTracking() => Observe(ReadDesign());

        private void OnDesignEdit(object? sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(CTANDouble.Text))
                RefreshMainDesignState();
        }

        private void OnMainBearingListChangedForDesign(object sender, RoutedEventArgs e) =>
            RefreshMainDesignState();

        private void NotifyDesignChanged()
        {
            if (notifying) return;
            notifying = true;
            try { MainDesignChanged?.Invoke(); }
            finally { notifying = false; }
        }

        internal void RefreshMainDesignState()
        {
            if (applying) return;
            var next = ReadDesign();
            if (observed?.Matches(next) == true) return;

            bool changed = pending != null || applied != null;
            Observe(next);
            pending = null;
            if (applied != null)
            {
                applied = null;
                mUIMainBearing.DrawMainBearingPage(Array.Empty<double>(), 0);
                Array.Clear(mBearingDrawPara);
            }
            notice = changed ? "参数已更改，请重新推荐或手动校核" : "";
            mLastCalculationSucceeded = false;
            mLastCalculationStatus = MainDesignStatus;
            NotifyDesignChanged();
        }

        private bool FinishAttempt(bool ok, string message, out string error)
        {
            error = ok ? "" : message;
            notice = error;
            mLastCalculationSucceeded = ok;
            mLastCalculationStatus = MainDesignStatus;
            NotifyDesignChanged();
            return ok;
        }

        internal bool TryPreviewMainBearing(out string error)
        {
            pending = null;
            try
            {
                if (!TryBuildMainBearingRequest(out var input, out var reason))
                    return FinishAttempt(false, reason, out error);
                RefreshMainDesignState();
                var before = ReadDesign();
                var output = new double[MainBearingOutputCount];
                MainBearingIsolatedNative.Recommend(input, output);
                int type = input[7] == 1 ? CTANBearing.AngularContactBallBearing : CTANBearing.TaperedRollerBearing;
                if (!TryValidateMainBearingResult(output, type, out reason)
                    || !mBearingMenuHelper.TryValidateAddBearingsList(output, out reason))
                    return FinishAttempt(false, reason, out error);
                if (!before.Matches(ReadDesign()))
                    return FinishAttempt(false, "参数已改变，请重新推荐。", out error);
                pending = new Proposal(before, input, output);
            }
            catch (Exception ex)
            {
                return FinishAttempt(false, "主轴承推荐失败，" + ex.Message, out error);
            }
            return FinishAttempt(true, "", out error);
        }

        internal void DiscardMainBearingPreview()
        {
            pending = null;
            notice = "";
            mLastCalculationSucceeded = applied != null;
            mLastCalculationStatus = MainDesignStatus;
            NotifyDesignChanged();
        }

        internal bool TryApplyMainBearingPreview(out string error)
        {
            var choice = pending;
            if (choice == null)
                return FinishAttempt(false, "没有有效的待应用方案，请重新推荐。", out error);

            string reason;
            try
            {
                if (!TryBuildMainBearingRequest(out var input, out reason)
                    || !ReferenceEquals(choice, pending) || !choice.Before.Matches(ReadDesign())
                    || !input.SequenceEqual(choice.Inputs)
                    || !mBearingMenuHelper.TryValidateAddBearingsList(choice.Output, out reason))
                {
                    pending = null;
                    return FinishAttempt(false, string.IsNullOrEmpty(reason)
                        ? "参数已改变，请重新推荐。" : reason, out error);
                }

                // 一次替换两端，忽略写入中间态引发的字段通知。
                applying = true;
                try
                {
                    mUIMainBearing.DrawMainBearingPage(choice.Output, input[6]);
                    if (!mBearingMenuHelper.TryAddBearingsList(choice.Output, out reason))
                        throw new InvalidOperationException(reason);
                    choice.Output.CopyTo(mBearingDrawPara, 0);
                    appliedPoint = input[6];
                    applied = ReadDesign();
                    Observe(applied);
                    pending = null;
                }
                finally { applying = false; }
            }
            catch (Exception ex)
            {
                pending = null;
                RefreshMainDesignState();
                mUIMainBearing.DrawMainBearingPage(applied == null ? Array.Empty<double>() : mBearingDrawPara, appliedPoint);
                return FinishAttempt(false, "应用方案失败，" + ex.Message, out error);
            }
            return FinishAttempt(true, "", out error);
        }

        private double appliedPoint;


        private bool TryBuildMainBearingRequest(out double[] inForceVector, out string error)
        {
            inForceVector = Array.Empty<double>();
            error = string.Empty;
            if (mDataStorageDict == null)
            {
                error = "主轴承输入参数未初始化。";
                return false;
            }
            if (!ShellCalculationFreshness.TryValidateAndCommitActionInputs(
                    this,
                    sMainBearingInputKeys,
                    out string inputError))
            {
                error = inputError;
                return false;
            }

            string[] loadKeys = new[]
            {
                "Fx", "Fy", "Fz", "Mx", "My", "Mz", "作用点的Z轴坐标"
            };
            double[] loadValues = new double[loadKeys.Length];
            for (int i = 0; i < loadKeys.Length; i++)
            {
                if (!TryGetFiniteInput(loadKeys[i], out loadValues[i]))
                {
                    error = "主轴承输入参数“" + loadKeys[i] + "”必须为有限数值。";
                    return false;
                }
            }

            if (!TryGetFiniteInput("主轴承类型", out double bearingTypeSwitch)
                || (bearingTypeSwitch != 0d && bearingTypeSwitch != 1d))
            {
                error = "主轴承类型必须为 0（圆锥滚子轴承）或 1（角接触球轴承）。";
                return false;
            }
            if (!TryGetFiniteInput("轴承转速", out double speed) || speed <= 0d)
            {
                error = "轴承转速必须为有限正数（大于 0）。";
                return false;
            }
            if (!TryGetFiniteInput("主轴许用弯曲正应力", out double allowedBending) || allowedBending <= 0d)
            {
                error = "主轴许用弯曲正应力必须为有限正数（大于 0）。";
                return false;
            }
            if (!TryGetFiniteInput("主轴许用剪应力", out double allowedShear) || allowedShear <= 0d)
            {
                error = "主轴许用剪应力必须为有限正数（大于 0）。";
                return false;
            }
            if (!TryGetFiniteInput("轴承设计寿命", out double designLife) || designLife <= 0d)
            {
                error = "轴承设计寿命必须为有限正数（大于 0）。";
                return false;
            }

            inForceVector = new double[MainBearingInputCount]
            {
                loadValues[0], loadValues[1], loadValues[2],
                loadValues[3], loadValues[4], loadValues[5],
                loadValues[6], bearingTypeSwitch, speed,
                allowedBending, allowedShear, designLife
            };
            return true;
        }

        private static bool TryValidateMainBearingResult(double[] outData, int requestedType, out string error)
        {
            error = string.Empty;
            if (outData == null || outData.Length != MainBearingOutputCount)
            {
                error = "主轴承推荐输出尺寸无效。";
                return false;
            }
            if (outData[0] == -1d && outData[1] == -1d)
            {
                error = "未找到按设计寿命筛选满足要求的主轴承。";
                return false;
            }
            for (int i = 0; i < outData.Length; i++)
            {
                if (!IsFiniteValue(outData[i]))
                {
                    error = "主轴承推荐输出包含非有限数值。";
                    return false;
                }
            }
            if (outData[20] != CTANBearing.TaperedRollerBearing
                && outData[20] != CTANBearing.AngularContactBallBearing)
            {
                error = "主轴承推荐输出轴承类型无效。";
                return false;
            }
            if (outData[20] != requestedType)
            {
                error = "主轴承推荐输出轴承类型与请求不一致。";
                return false;
            }
            string dimensionError = ValidateMainBearingOutputDimensions(outData, requestedType);
            if (!string.IsNullOrEmpty(dimensionError))
            {
                error = dimensionError;
                return false;
            }
            return true;
        }

    }
}
