using System;
using EFT.InputSystem;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace DynamicMaps.Utils
{
    internal class MiniMapPositionInputNode : InputNode
    {
        public MiniMapPositionInputNode(IntPtr pointer) : base(pointer)
        {
        }

        public override ETranslateResult TranslateCommand(ECommand command)
        {
            if (command == ECommand.ToggleAlternativeShooting || command == ECommand.EndAlternativeShooting)
                return ETranslateResult.Ignore;

            return GetDefaultBlockResult(command);
        }

        public override void TranslateAxes(ref Il2CppStructArray<float> axes)
        {
            axes = null;
        }

        public override ECursorResult ShouldLockCursor()
        {
            return ECursorResult.ShowCursor;
        }
    }
}
