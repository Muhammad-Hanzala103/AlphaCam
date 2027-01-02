package app.alphacam.mobile

/** Main thread only. A Start tap authorizes one service start in this process. */
internal class StreamChoice {
    var mode = 0
        private set
    private var sequence = 0L
    private var pending = 0L

    fun select(value: Int) {
        pending = 0
        mode = if (value in 0..2) value else 0
    }

    fun arm(): Long {
        pending = ++sequence
        return pending
    }

    fun valid(ticket: Long) = ticket != 0L && ticket == pending

    fun consume(ticket: Long, microphoneGranted: Boolean): Int {
        if (!valid(ticket)) return -1
        pending = 0
        if (mode != 0 && !microphoneGranted) {
            select(0)
            return -1
        }
        return mode
    }
}
