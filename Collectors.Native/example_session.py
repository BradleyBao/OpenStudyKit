from example import run_example

if __name__ == "__main__":
    run_example(4, {
        "thresholdSeconds": 3,
        "recordLock": False,
        "recordSleep": False,
    }, "Wait three seconds without input, then move the mouse to see idle and active states.")
