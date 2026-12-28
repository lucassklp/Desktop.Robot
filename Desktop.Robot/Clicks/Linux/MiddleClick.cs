namespace Desktop.Robot.Clicks.Linux
{
    internal record MiddleClick(int delay) : IClick
    {
        public int Delay => delay;

        public void ExecuteMouseDown(MouseContext context)
        {
            Common.Click(context, true, Common.CENTER_BUTTON);
        }

        public void ExecuteMouseUp(MouseContext context)
        {
            Common.Click(context, false, Common.CENTER_BUTTON);
        }
    }
}
