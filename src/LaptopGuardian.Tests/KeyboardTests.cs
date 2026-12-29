using LaptopGuardian.Core;

namespace LaptopGuardian.Tests;

public class KeyboardTests
{
    [Fact]
    public void The_hook_installs_on_its_own_thread_and_comes_off_cleanly()
    {
        // Version 1 hooked the keyboard on the UI thread; Windows silently drops a low-level hook whose
        // thread is too busy to answer, so version 2 gives it a thread and message loop of its own.
        using var k = new KeyboardDebouncer();
        k.Start();
        Assert.True(k.Running);
        k.Dispose();
        SpinWait.SpinUntil(() => !k.Running, TimeSpan.FromSeconds(2));
        Assert.False(k.Running);
    }

    [Fact]
    public void Starting_twice_is_harmless()
    {
        using var k = new KeyboardDebouncer();
        k.Start();
        k.Start();
        Assert.True(k.Running);
    }

    // Presses as a keyboard sent them: "d" down or "u" up, then milliseconds. Returns the key-downs that got through.
    static int Typed(KeyboardDebouncer k, uint vk, string events)
    {
        int through = 0;
        foreach (var e in events.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool down = e[0] == 'd';
            if (!k.Swallow(vk, down, uint.Parse(e[1..])) && down) through++;
        }
        return through;
    }

    const uint T = 0x54, Y = 0x59, I = 0x49, O = 0x4F, R = 0x52;

    [Theory]
    // Each line is one press of a failing T key, recorded on 2026-12-28: its contact closed and opened two or
    // three times. The old 50 ms rule let 1692 go but typed 1775 as a second T; every one of these is one T.
    [InlineData("d1636 u1648 d1692 u1698 d1775 u1781")]
    [InlineData("d5326 u5328 d5366 u5377 d5422 u5441 d5494 u5503")]
    [InlineData("d8255 u8263 d8305 u8352 d8392 u8400")]         // a 47 ms contact in the middle does not end it
    [InlineData("d17417 u17512 d17524 u17532 d17584 u17608")]   // a real hold, then the release chatters
    [InlineData("d20708 u20716 d20749 u20775 d20843 u20852")]
    [InlineData("d26526 u26638 d26643 u26656 d26695 u26714")]
    [InlineData("d30939 u30950 d30987 u31019 d31107 u31117")]   // an 88 ms gap, the longest seen
    [InlineData("d32383 u32484 d32500 u32504 d32544 u32564")]
    public void A_failing_contact_types_one_letter_per_press(string press)
    {
        var k = new KeyboardDebouncer();
        Assert.Equal(1, Typed(k, T, press));
    }

    [Fact]
    public void The_same_presses_lost_no_letter_in_a_row()
    {
        // The whole recording of T: ten presses, two of them real T s 152 ms apart in "constantly" (18603, 18770).
        var k = new KeyboardDebouncer();
        const string all = "d1636 u1648 d1692 u1698 d1775 u1781 d5326 u5328 d5366 u5377 d5422 u5441 d5494 u5503 " +
                           "d8255 u8263 d8305 u8352 d8392 u8400 d17417 u17512 d17524 u17532 d17584 u17608 d18603 u18618 " +
                           "d18770 u18775 d20708 u20716 d20749 u20775 d20843 u20852 d26526 u26638 d26643 u26656 d26695 u26714 " +
                           "d30939 u30950 d30987 u31019 d31107 u31117 d32383 u32484 d32500 u32504 d32544 u32564";
        Assert.Equal(10, Typed(k, T, all));
        Assert.True(k.SuppressedCount > 0);
        Assert.Equal((int)T, k.SuppressedByKey()[0].Vk);
    }

    [Fact]
    public void A_failing_key_stays_failing_through_a_press_of_normal_length()
    {
        // Recorded with 2.4.1 running, 2026-12-28 20:10: three real T presses. The last was held 43 ms, long enough
        // to pass for a finger, and 62 ms later the contact closed again for 3 ms; 2.4.1 typed that as a second T.
        var k = new KeyboardDebouncer();
        Assert.Equal(3, Typed(k, T, "d227917 u227925 d230155 u230161 d230254 u230260 d230304 u230373 " +
                                    "d232341 u232384 d232446 u232449"));
    }

    [Fact]
    public void A_key_marked_failing_is_let_go_after_ten_minutes()
    {
        var k = new KeyboardDebouncer();
        Assert.Equal(1, Typed(k, T, "d1000 u1008 d1060 u1070"));                         // marked failing
        uint later = 1070 + KeyboardDebouncer.FailingForMs + 1;
        Assert.Equal(2, Typed(k, T, $"d{later} u{later + 43} d{later + 105} u{later + 180}")); // 62 ms apart, healthy again
    }

    [Fact]
    public void Healthy_keys_and_quick_double_letters_still_type()
    {
        var k = new KeyboardDebouncer();
        Assert.Equal(1, Typed(k, R, "d3867 u3991"));
        Assert.Equal(2, Typed(k, R, "d10000 u10080 d10150 u10230"));            // "rr" typed quickly: 70 ms between
        Assert.Equal(1, Typed(k, O, "d4983 u5051 d5057 u5068"));                // a release that bounced once
        Assert.Equal(1, Typed(k, Y, "d13495 u13505 d13547 u13551"));            // a short contact, then one bounce
        Assert.Equal(2, Typed(k, I, "d23764 u23770 d23937 u23950"));            // "until I": a second I 167 ms on
    }

    [Fact]
    public void Holding_a_key_still_repeats()
    {
        var k = new KeyboardDebouncer();
        Assert.Equal(4, Typed(k, T, "d100 u105 d140 d640 d673 d706 u720"));       // a chattering start, then held
    }

    [Fact]
    public void Turned_off_it_lets_every_contact_through()
    {
        var k = new KeyboardDebouncer { Enabled = false };
        Assert.Equal(3, Typed(k, T, "d1636 u1648 d1692 u1698 d1775 u1781"));
    }
}
