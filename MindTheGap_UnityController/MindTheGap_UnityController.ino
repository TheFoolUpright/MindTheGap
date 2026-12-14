// Mind The Gap Navigator controller. Arduino Uno, USB serial, 9600 baud.
// STATE fields are switch mask, button mask, and calibrated dial position (1-9).
// BTN edges are 1-based. STATE uses bit 0 for A2 and bit 0 for R1C1.
// ALERT|1 and ALERT|0 switch the warning LED.
// BUZZ|E starts the enemy pattern, BUZZ|M starts a message pulse, BUZZ|0 stops vibration.

#include <string.h>

const byte rowCount = 4;
const byte columnCount = 5;
const byte switchCount = 4;
const byte rowPins[rowCount] = {13, 12, 11, 10};
const byte columnPins[columnCount] = {4, 5, 6, 7, 8};
const byte switchPins[switchCount] = {A2, A3, A4, A5};
const byte dialPin = A0;
const int dialThresholds[] = {990, 885, 744, 596, 439, 288, 142, 34};
const byte dialSampleCount = 7;
const unsigned long dialSampleIntervalMs = 3;
const byte ledPin = 9;
const byte motorPin = 3;
const byte enemyBuzzPulseCount = 3;
const unsigned long enemyBuzzPulseMs = 75;
const unsigned long enemyBuzzGapMs = 120;
const unsigned long enemyBuzzCycleMs = enemyBuzzPulseMs + enemyBuzzGapMs;
const unsigned long enemyBuzzDurationMs = enemyBuzzCycleMs * enemyBuzzPulseCount - enemyBuzzGapMs;
const unsigned long messageBuzzDurationMs = 120;
const unsigned long debounceMs = 30;
const unsigned long stateIntervalMs = 250;

byte switchMask = 0;
unsigned long buttonMask = 0;
unsigned long lastStateTime = 0;
unsigned long lastDialSampleTime = 0;
int dialSamples[dialSampleCount];
byte dialSamplesRead = 0;
byte dialPosition = 0;
byte dialCandidate = 0;

bool rawSwitches[switchCount] = {};
unsigned long switchChangedAt[switchCount] = {};
bool rawButtons[rowCount][columnCount] = {};
unsigned long buttonChangedAt[rowCount][columnCount] = {};

char command[8];
byte commandLength = 0;
bool discardCommand = false;
bool motorPulses = false;
unsigned long motorStartedAt = 0;
unsigned long motorDurationMs = 0;

void sendState()
{
    Serial.print(F("STATE|"));
    Serial.print(switchMask);
    Serial.print('|');
    Serial.print(buttonMask);
    // The first complete sample block establishes the dial position.
    if (dialPosition != 0)
    {
        Serial.print('|');
        Serial.print(dialPosition);
    }
    Serial.println();
    lastStateTime = millis();
}

byte decodeDial(int raw)
{
    // On this controller the analog value falls as the dial number rises.
    const byte boundaryCount = sizeof(dialThresholds) / sizeof(dialThresholds[0]);
    byte index = 0;
    while (index < boundaryCount && raw <= dialThresholds[index])
        index++;

    return index + 1;
}

void readDial()
{
    unsigned long now = millis();
    if (now - lastDialSampleTime < dialSampleIntervalMs)
        return;

    lastDialSampleTime = now;
    int raw = analogRead(dialPin);

    byte index = dialSamplesRead;
    while (index > 0 && dialSamples[index - 1] > raw)
    {
        dialSamples[index] = dialSamples[index - 1];
        index--;
    }
    dialSamples[index] = raw;
    dialSamplesRead++;
    if (dialSamplesRead < dialSampleCount)
        return;

    dialSamplesRead = 0;
    byte position = decodeDial(dialSamples[dialSampleCount / 2]);

    // Confirm changes across two sample blocks to avoid jitter at a boundary.
    if (position != dialPosition && (dialPosition == 0 || position == dialCandidate))
    {
        dialPosition = position;
        sendState();
    }
    dialCandidate = position;
}

void sendButton(byte row, byte column, bool down)
{
    Serial.print(F("BTN|R"));
    Serial.print(row + 1);
    Serial.print('C');
    Serial.print(column + 1);
    Serial.println(down ? F("|DOWN") : F("|UP"));
}

void readSwitches()
{
    byte previousMask = switchMask;
    unsigned long now = millis();
    for (byte i = 0; i < switchCount; i++)
    {
        bool on = digitalRead(switchPins[i]) == LOW;
        if (on != rawSwitches[i])
        {
            rawSwitches[i] = on;
            switchChangedAt[i] = now;
        }

        if (now - switchChangedAt[i] >= debounceMs)
        {
            byte bit = 1 << i;
            if (on)
                switchMask |= bit;
            else
                switchMask &= ~bit;
        }
    }

    if (switchMask != previousMask)
        sendState();
}

void readButtons()
{
    unsigned long previousMask = buttonMask;
    unsigned long now = millis();
    for (byte row = 0; row < rowCount; row++)
    {
        digitalWrite(rowPins[row], LOW);
        pinMode(rowPins[row], OUTPUT);
        delayMicroseconds(50);

        for (byte column = 0; column < columnCount; column++)
        {
            bool down = digitalRead(columnPins[column]) == LOW;
            if (down != rawButtons[row][column])
            {
                rawButtons[row][column] = down;
                buttonChangedAt[row][column] = now;
            }

            unsigned long bit = 1UL << (row * columnCount + column);
            bool wasDown = (buttonMask & bit) != 0;
            if (down == wasDown || now - buttonChangedAt[row][column] < debounceMs)
                continue;

            if (down)
                buttonMask |= bit;
            else
                buttonMask &= ~bit;
            sendButton(row, column, down);
        }

        pinMode(rowPins[row], INPUT);
    }

    if (buttonMask != previousMask)
        sendState();
}

void stopMotor()
{
    motorDurationMs = 0;
    digitalWrite(motorPin, LOW);
}

void startMotor(unsigned long duration, bool pulses)
{
    motorStartedAt = millis();
    motorDurationMs = duration;
    motorPulses = pulses;
    digitalWrite(motorPin, HIGH);
}

void updateMotor()
{
    if (motorDurationMs == 0)
        return;

    unsigned long elapsed = millis() - motorStartedAt;
    if (elapsed >= motorDurationMs)
    {
        stopMotor();
        return;
    }

    bool on = !motorPulses || elapsed % enemyBuzzCycleMs < enemyBuzzPulseMs;
    digitalWrite(motorPin, on ? HIGH : LOW);
}

void readCommands()
{
    while (Serial.available() > 0)
    {
        char incoming = static_cast<char>(Serial.read());
        if (incoming == '\r' || incoming == '\n')
        {
            if (!discardCommand)
            {
                command[commandLength] = '\0';
                if (strcmp(command, "ALERT|1") == 0)
                    digitalWrite(ledPin, HIGH);
                else if (strcmp(command, "ALERT|0") == 0)
                    digitalWrite(ledPin, LOW);
                else if (strcmp(command, "BUZZ|E") == 0)
                    startMotor(enemyBuzzDurationMs, true);
                else if (strcmp(command, "BUZZ|M") == 0)
                    startMotor(messageBuzzDurationMs, false);
                else if (strcmp(command, "BUZZ|0") == 0)
                    stopMotor();
            }
            commandLength = 0;
            discardCommand = false;
        }
        else if (!discardCommand)
        {
            if (commandLength < sizeof(command) - 1)
                command[commandLength++] = incoming;
            else
                discardCommand = true;
        }
    }
}

void setup()
{
    Serial.begin(9600);
    pinMode(dialPin, INPUT);

    for (byte i = 0; i < switchCount; i++)
    {
        pinMode(switchPins[i], INPUT_PULLUP);
        rawSwitches[i] = digitalRead(switchPins[i]) == LOW;
        if (rawSwitches[i])
            switchMask |= 1 << i;
    }

    for (byte column = 0; column < columnCount; column++)
        pinMode(columnPins[column], INPUT_PULLUP);

    for (byte row = 0; row < rowCount; row++)
    {
        digitalWrite(rowPins[row], LOW);
        pinMode(rowPins[row], INPUT);
    }

    pinMode(ledPin, OUTPUT);
    pinMode(motorPin, OUTPUT);
    digitalWrite(ledPin, LOW);
    stopMotor();

    sendState();
}

void loop()
{
    readDial();
    readSwitches();
    readButtons();
    readCommands();

    updateMotor();

    if (millis() - lastStateTime >= stateIntervalMs)
        sendState();
}
