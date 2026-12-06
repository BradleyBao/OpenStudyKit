from example import run_example

if __name__ == "__main__":
    run_example(8, {
        "intervalSeconds": 5,
        "includeEmptyIntervals": False,
        "selectedKeys": ["Alt", "Enter"],
        "preciseLogging": False,
    }, "Press keys on the current Windows desktop to see interval counts.")
