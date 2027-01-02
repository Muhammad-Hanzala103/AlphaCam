package app.alphacam.mobile

import org.junit.Test

class StreamChoiceTest {
    private val choice = StreamChoice()

    @Test fun permissionAloneCannotEnableMic() {
        check(choice.consume(0, true) == -1)
        check(choice.consume(choice.arm(), true) == 0)
        check(choice.consume(choice.arm(), false) == 0)
        check(StudioLink.dials[35].initial == 1)
    }

    @Test fun micRequiresFreshStartAndPermission() {
        for (mode in 1..2) {
            choice.select(mode)
            val ticket = choice.arm()
            check(choice.consume(ticket, true) == mode)
            check(choice.consume(ticket, true) == -1)
            check(choice.consume(choice.arm(), false) == -1)
            check(choice.mode == 0)
        }
    }

    @Test fun stopOrReselectionInvalidatesOutstandingRequests() {
        choice.select(1)
        val waiting = choice.arm()
        choice.select(0)
        check(choice.consume(waiting, true) == -1)
        val video = choice.arm()
        choice.select(2)
        check(choice.consume(video, true) == -1)
        choice.select(99)
        check(choice.consume(choice.arm(), true) == 0)
    }
}
