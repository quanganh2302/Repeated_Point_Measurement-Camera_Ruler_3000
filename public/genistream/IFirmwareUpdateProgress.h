// Copyright 2023-2024 SICK AG. All rights reserved.
#pragma once

#include <chrono>
#include <string>

namespace genistream {

/** Handle for reading firmware update progress information. */
class IFirmwareUpdateProgress
{
public:
  /** State of firmware update. */
  enum class State
  {
    /** Firmware package is being transferred to the camera. */
    Transferring,
    /** The firmware on the camera is being updated. */
    Updating,
    /** Transfer or update process failed and was interrupted. */
    Error,
    /** Firmware was successfully updated. */
    Complete
  };

public:
  virtual ~IFirmwareUpdateProgress() = default;

  /**
   * \return the current state of the process of transferring and updating the
   *         firmware of the camera
   * \note A heuristic method is used to detect completion of firmware update.
   *       It is not possible to guarantee with 100% accuracy that a firmware
   *       update was successful since a disconnected camera may mean reboot
   *       because of finished update or a spontaneous error.
   */
  virtual State getState() = 0;

  /**
   * \return an error message describing why the update failed, i.e., why the
   *         \ref IFirmwareUpdateProgress::State is \ref
   *         IFirmwareUpdateProgress::State::Error
   */
  virtual std::string getErrorMessage() = 0;

  /**
   * \return estimated progress of transfer step, where 0.0 is not started and
   *         1.0 is finished
   */
  virtual double getTransferProgress() = 0;

  /**
   * \return estimated progress of update step, where 0.0 is not started and 1.0
   *         is finished
   */
  virtual double getUpdateProgress() = 0;

  /** \return estimated time left of update step */
  virtual std::chrono::seconds getRemainingUpdateTime() = 0;

  /**
   * Blocking call that waits for update to complete, or fail.
   *
   * \return true if the update completed successfully
   */
  virtual bool waitForCompletion() = 0;

  /**
   * Blocking call that waits for update to successfully complete.
   *
   * \throws GenIStreamException if the update was not successful
   */
  virtual void waitForSuccessOrThrow() = 0;
};

}
