namespace Ppapd.Daemon.Tests;

public sealed class DeliveryStatesTests
{
    /// <summary>The order of docs/PRD.md F-2.4, the state shown first at the front.</summary>
    private static readonly DeliveryState[] Order =
    [
        DeliveryState.Blocked, DeliveryState.Mismatch, DeliveryState.ExtractFailed,
        DeliveryState.Waiting, DeliveryState.Delivered, DeliveryState.None,
    ];

    [Fact]
    public void Each_state_is_shown_before_every_state_after_it_in_the_order_of_the_requirements()
    {
        for (var first = 0; first < Order.Length; first++)
        {
            Assert.Equal(Order[first], DeliveryStates.MostPressing(Order[first..].Reverse()));
        }
    }

    [Fact]
    public void A_mail_in_no_state_shows_none()
    {
        Assert.Equal(DeliveryState.None, DeliveryStates.MostPressing([]));
    }
}
