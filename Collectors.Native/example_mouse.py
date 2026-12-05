from example import run_example

if __name__ == "__main__":
    run_example(1, {
        "clicks": True,
        "doubleClicks": True,
        "scroll": True,
        "movement": False,
        "coordinates": False,
        "applicationName": False,
        "windowTitle": False,
    }, "Click or scroll to see Mouse Activity events.")
