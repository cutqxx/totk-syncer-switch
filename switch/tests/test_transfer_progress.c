#include "test.h"
#include "transfer_progress.h"

static void the_percent_is_whole_clamped_and_unknown_without_a_total(void)
{
    CHECK_INT_EQ(transfer_progress_percent(0, 0), -1);
    CHECK_INT_EQ(transfer_progress_percent(10, -1), -1);
    CHECK_INT_EQ(transfer_progress_percent(0, 1000), 0);
    CHECK_INT_EQ(transfer_progress_percent(999, 1000), 99); /* rounded down: 100% only when everything moved */
    CHECK_INT_EQ(transfer_progress_percent(1000, 1000), 100);
    CHECK_INT_EQ(transfer_progress_percent(1500, 1000), 100);
    CHECK_INT_EQ(transfer_progress_percent(-5, 1000), 0);
    CHECK_INT_EQ(transfer_progress_percent(20000000LL * 50, 20000000LL * 100), 50); /* no overflow on big saves */
}

void run_transfer_progress_tests(void)
{
    RUN_TEST(the_percent_is_whole_clamped_and_unknown_without_a_total);
}
