// Copyright 2024 SICK AG. All rights reserved.
#pragma once

#include <memory>

namespace genistream { namespace frame {
class IFrame;
}}

namespace genistream { namespace processing {

/**
 * Interface for image processing filters, that can be applied to \ref
 * frame::IFrame "frames".
 *
 * Create filters by using the \ref Filters class.
 *
 * \incubating
 */
class IProcessingFilter
{
public:
  virtual ~IProcessingFilter() = default;

  /**
   * Applies the filter to a frame.
   *
   * \note The filter may modify the input frame or return a new frame.
   * \param frame The frame to apply the filter to.
   * \return The filtered frame.
   */
  virtual std::shared_ptr<frame::IFrame>
  process(std::shared_ptr<frame::IFrame> frame) = 0;
};

/**
 * Factory class for creating image processing filters.
 *
 * \incubating
 */
class Filters
{
public:
  /**
   * Creates a new filter that shifts the red, green and blue color channels of
   * a frame, by a given amount of lines.
   *
   * This filter is useful for doing color registration, that is, fixing the
   * position misalignment errors of the separate color channels, due to the
   * geometry of camera setup. In Ranger3 cameras with color support, the
   * different color channels red, green and blue are captured on different
   * parts of camera sensor, hence there will be some color registration errors
   * in acquired color component data.
   *
   * The shifting direction is in positive Y-direction, meaning a color channel
   * can be shifted to a later grabbed line.
   *
   * The filter is stateful. Applying this filter sequentially to a stream of
   * frames will push the last lines of color data shifted out from one frame
   * into the beginning of next frame. Zeros are shifted into the first frame.
   * If consecutive frames are deemed to not belong to each other, having
   * nonconsecutive frame ID, different widths or similar discrepancy, shifted
   * lines are not shared between frames and zeros are shifted into the latter
   * frame.
   *
   * Suitable shift values can be found by practical experimentation in the
   * actual camera setup. The color registration error can be seen by capturing
   * frames from a white paper with black lines or an object with distinct color
   * transitions. Adjust the parameters for red, green and blue shift until
   * color registration error is minimized.
   *
   * \see For similar registration error problems and analog reasoning in color
   *      printing, see Wikipedia article on Printing registration
   *      https://en.wikipedia.org/wiki/Printing_registration
   * \note This filter modifies the input frame in place.
   * \incubating
   */
  static std::shared_ptr<IProcessingFilter>
  createColorShiftFilter(size_t redShift, size_t greenShift, size_t blueShift);
};

}}
