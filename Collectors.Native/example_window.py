from example import run_example

if __name__ == "__main__":
    run_example(2, {
        "focus": True,
        "minimize": True,
        "restore": True,
        "applicationName": True,
        "windowTitle": False,
    }, "Switch between windows, or minimize and restore one, to see Window Activity events.")
